using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Core.Run
{
    /// <summary>파티의 한 사람: 판 내내 이어지는 체력 · 덱 · 장비.</summary>
    public sealed class PartyMember
    {
        public CharacterDef Def;
        public int Slot;
        public int Hp;
        public readonly List<string> Deck = new List<string>();
        public readonly Dictionary<EquipSlot, EquipmentDef> Equipment = new Dictionary<EquipSlot, EquipmentDef>();

        /// <summary>신내림 (판을 시작할 때 이 PC 기록에서 복사, 판 동안 그대로).</summary>
        public ShinLevels Shin = new ShinLevels();

        public int MaxHp => Def.MaxHp + EquipStats.Sum(Equipment.Values, "max_hp") + ShinHp;
        public int ShinHp;  // 신내림 체력 (GameDatabase.ShinValue로 정함)
    }

    public enum RunPhase { ChooseNode, Battle, Reward, Shop, Rest, Won, Lost }

    /// <summary>보상 하나: 카드 또는 장비.</summary>
    public sealed class RewardOption
    {
        public CardDef Card;
        public EquipmentDef Equipment;
        public string Name => Card != null ? Card.Name : Equipment.Name;
    }

    /// <summary>전투 결과 보상: 공용 엽전 · 오색천 + 캐릭터마다 3개 중 1개.</summary>
    public sealed class BattleReward
    {
        public string Grade;
        public int Coins, Cloth, CoinsStolen;
        public readonly List<List<RewardOption>> Options = new List<List<RewardOption>>(); // 파티 순서대로
        public readonly List<bool> Done = new List<bool>();
        public bool AllDone => Done.All(d => d);
    }

    /// <summary>
    /// 한 판 진행 (1장: 지도 12층 → 강제 휴식 → 보스). 규칙만 계산하고 화면 · 네트워크와 상관없다.
    /// 명령이 잘못되면 이유(글)를 돌려주고 아무것도 바꾸지 않는다. 성공하면 null.
    /// </summary>
    public sealed partial class RunState
    {
        public readonly GameDatabase Db;
        public Rng Rng { get; private set; }   // 저장할 때 새 씨앗으로 다시 시작 (RunSave.ToSave)
        public readonly RunMap Map;
        public readonly List<PartyMember> Party = new List<PartyMember>();
        /// <summary>판 안 재화 (2026-12-19 정지원): 엽전 = 카드 사기 · 팔기, 오색천 = 장비 사기 · 강화. 파티 공용. 옥구슬은 없앰.</summary>
        public int Coins, Cloth;
        /// <summary>영력 점수 · 해금 퀘스트용 기록.</summary>
        public RunRecord Record = new RunRecord();
        /// <summary>판 번호 (영력을 한 판에 한 번만 받게). 판을 새로 시작할 때 정함.</summary>
        public int RunId;
        public MapNode Current { get; private set; }
        public RunPhase Phase { get; private set; } = RunPhase.ChooseNode;
        public BattleReward Reward { get; private set; }
        public EncounterDef CurrentEncounter { get; private set; }
        public readonly List<string> Log = new List<string>();

        /// <summary>지나온 칸 (지도에 표시).</summary>
        public readonly List<int> Visited = new List<int>();

        HashSet<string> usedElites = new HashSet<string>();
        string lastEncounter;

        /// <summary>저장한 판 불러오기용 (RunSave.cs).</summary>
        RunState(GameDatabase db, Rng rng, RunMap map)
        {
            Db = db; Rng = rng; Map = map;
        }

        public RunState(GameDatabase db, IList<string> characterIds, int seed)
        {
            Db = db;
            Rng = new Rng(seed);
            for (int i = 0; i < characterIds.Count; i++)
            {
                var def = db.Characters[characterIds[i]];
                var m = new PartyMember { Def = def, Slot = i, Hp = def.MaxHp };
                m.Deck.AddRange(db.BuildStarterDeck(def.Id));
                Party.Add(m);
            }
            Map = MapGenerator.Generate(db, Rng);
            Record.Begin(this);
            RunId = (Guid.NewGuid().GetHashCode() & int.MaxValue) | 1;
            Log.Add(L.T("판 시작"));
        }

        // ================= 지도 =================

        /// <summary>지금 고를 수 있는 칸.</summary>
        public List<MapNode> Choices()
        {
            if (Phase != RunPhase.ChooseNode) return new List<MapNode>();
            if (Current == null) return Map.OnFloor(1).ToList();
            return Current.Next.Select(Map.Get).ToList();
        }

        /// <summary>칸을 고름. 멀티에서는 투표 결과(동률이면 방장)를 넣는다.</summary>
        public string Choose(int nodeId)
        {
            if (Phase != RunPhase.ChooseNode) return L.T("지금은 칸을 고를 때가 아님");
            var node = Choices().FirstOrDefault(n => n.Id == nodeId);
            if (node == null) return L.T("갈 수 없는 칸");
            Current = node;
            Visited.Add(node.Id);
            Log.Add($"{node}");
            switch (node.Type)
            {
                case NodeType.Battle:
                case NodeType.Elite:
                case NodeType.Boss:
                    CurrentEncounter = PickEncounter(node);
                    Phase = RunPhase.Battle;
                    break;
                case NodeType.Rest:
                    Phase = RunPhase.Rest;
                    break;
                default:
                    Phase = RunPhase.Shop;
                    OpenShop(node.Type);
                    break;
            }
            return null;
        }

        EncounterDef PickEncounter(MapNode node)
        {
            var pool = Db.Encounters.Where(e => e.Kind == node.Type && node.Floor >= e.MinFloor && node.Floor <= e.MaxFloor).ToList();
            if (node.Type == NodeType.Boss) pool = Db.Encounters.Where(e => e.Kind == NodeType.Boss).ToList();
            // 같은 엘리트는 한 판에 한 번, 일반 전투는 바로 전과 다른 것
            var fresh = pool.Where(e => !usedElites.Contains(e.Id) && e.Id != lastEncounter).ToList();
            if (fresh.Count > 0) pool = fresh;
            int total = pool.Sum(e => Math.Max(1, e.Weight));
            int r = Rng.Next(total);
            var pick = pool[pool.Count - 1];
            foreach (var e in pool) { int w = Math.Max(1, e.Weight); if (r < w) { pick = e; break; } r -= w; }
            if (pick.Kind == NodeType.Elite) usedElites.Add(pick.Id);
            lastEncounter = pick.Id;
            return pick;
        }

        // ================= 전투 =================

        /// <summary>
        /// 판을 시작할 때 신내림 단계를 넣는다 (혼자 하기: 이 PC 기록). 체력도 늘어난 최대 체력으로.
        /// 「물어볼 것」 멀티에서 다른 사람 캐릭터의 신내림은 아직 전달하지 않음.
        /// </summary>
        public void SetShin(Func<string, ShinLevels> levelsOf)
        {
            foreach (var m in Party)
            {
                m.Shin = Db.CleanShin(levelsOf(m.Def.Id));
                bool full = m.Hp >= m.MaxHp;
                m.ShinHp = Db.ShinValue(m.Shin, "hp");
                if (full) m.Hp = m.MaxHp;
            }
        }

        public BattleCore CreateBattle()
        {
            if (Phase != RunPhase.Battle) throw new InvalidOperationException("전투 칸이 아님");
            var setups = Party.Select(m => new AllySetup
            {
                CharacterId = m.Def.Id, Slot = m.Slot, Hp = m.Hp, DeckCardIds = m.Deck.ToList(),
                Equipment = m.Equipment.Values.ToList(), Shin = m.Shin,
            }).ToList();
            return new BattleCore(Db, setups, CurrentEncounter.EnemyIds, Rng.Next(int.MaxValue), Current?.Floor ?? 1);
        }

        /// <summary>끝난 전투를 판에 반영: 체력, 엽전 · 오색천 · 영력 기록, 보상 만들기.</summary>
        public string FinishBattle(BattleCore battle)
        {
            if (Phase != RunPhase.Battle) return L.T("전투 중이 아님");
            if (battle.State == BattleState.Running) return L.T("전투가 아직 안 끝남");

            foreach (var m in Party)
            {
                var a = battle.Allies.First(x => x.Def.Id == m.Def.Id);
                m.Hp = a.Hp;
            }

            if (battle.State == BattleState.Lost)
            {
                Phase = RunPhase.Lost;
                Log.Add(L.T("전멸 — 판 끝"));
                return null;
            }

            foreach (var m in Party)
            {
                int heal = EquipStats.Sum(m.Equipment.Values, "heal_after_battle");
                if (heal > 0) m.Hp = Math.Min(m.MaxHp, m.Hp + heal);
            }

            var grade = battle.Grade;
            var (coins, cloth) = Db.BattleRewards.TryGetValue(grade, out var v) ? v : (0, 0);
            Record.BattleWon(this, battle, Current.Type);

            if (Current.Type == NodeType.Boss)
            {
                Record.ChapterCleared(this);
                Phase = RunPhase.Won;
                Log.Add(L.T("보스 처치 — 판 클리어!"));
                return null;
            }

            int stolen = Math.Min(Coins + coins, battle.CoinsStolen);
            Coins += coins - stolen;
            Cloth += cloth;
            Reward = new BattleReward { Grade = grade, Coins = coins, Cloth = cloth, CoinsStolen = stolen };
            bool elite = Current.Type == NodeType.Elite;
            // 보상 종류는 전투마다 한 번: 카드면 모두 카드, 장비면 모두 장비 (2026-12-16 정지원).
            // 장비를 못 받는 캐릭터가 있으면 모두 카드.
            bool equip = Rng.Next(100) < Db.Setting("보상_장비확률", 20);
            var offers = Party.Select(m => MakeOffer(m, elite, equip)).ToList();
            if (equip && offers.Any(o => o.Count == 0)) offers = Party.Select(m => MakeOffer(m, elite, false)).ToList();
            foreach (var o in offers)
            {
                Reward.Options.Add(o);
                Reward.Done.Add(false);
            }
            Log.Add(L.F("승리: 성적 {0}, 엽전 +{1}", grade, coins) + (stolen > 0 ? L.F(" (도둑맞음 -{0})", stolen) : "") + L.F(", 오색천 +{0}", cloth));
            Phase = RunPhase.Reward;
            return null;
        }

        // ================= 보상 =================

        /// <summary>한 캐릭터의 보상 (equip이면 장비만, 아니면 카드만). 장비를 하나도 못 고르면 빈 목록.</summary>
        List<RewardOption> MakeOffer(PartyMember m, bool elite, bool equip)
        {
            int count = Db.Setting("보상_고를수", 3);
            var list = new List<RewardOption>();
            for (int tries = 0; list.Count < count && tries < 50; tries++)
            {
                RewardOption o = equip ? PickEquipment(m, elite, list) : PickCard(m, elite, list);
                if (o != null) list.Add(o);
                else if (equip) break;
            }
            return list;
        }

        /// <summary>그 캐릭터가 받을 수 있는 카드: 자기 고유 카드 + 직업군 공통 카드 (효과가 없는 카드는 뺌).</summary>
        public List<CardDef> CardPool(PartyMember m) =>
            Db.Cards.Values.Where(c => (c.OwnerCharacterId == m.Def.Id || (c.OwnerCharacterId == null && c.OwnerRole == m.Def.Role))
                                       && !c.Effects.All(s => s.Op == "none")).ToList();

        RewardOption PickCard(PartyMember m, bool elite, List<RewardOption> taken)
        {
            var pool = CardPool(m).Where(c => !taken.Any(t => t.Card == c)).ToList();
            // 엘리트는 희귀 이상만. 희귀도는 둘 다 run_settings.csv 확률로 고름 (엘리트는 일반을 뺀 나머지 비율)
            var rarities = pool.Select(c => c.Rarity).Distinct().ToList();
            if (elite && rarities.Any(r => r >= Rarity.Rare)) rarities = rarities.Where(r => r >= Rarity.Rare).ToList();
            var rarity = WeightedRarity(rarities, "보상_카드_");
            pool = pool.Where(c => c.Rarity == rarity).ToList();
            return pool.Count == 0 ? null : new RewardOption { Card = Rng.Pick(pool) };
        }

        RewardOption PickEquipment(PartyMember m, bool elite, List<RewardOption> taken)
        {
            var pool = Db.Equipment.Values.Where(e => !taken.Any(t => t.Equipment == e)
                                                      && !m.Equipment.Values.Any(x => x.BaseId == e.BaseId)).ToList();
            if (pool.Count == 0) return null;
            var grades = pool.Select(e => e.Grade).Distinct().ToList();
            var grade = WeightedRarity(grades, elite ? "엘리트_장비_" : "보상_장비_");
            pool = pool.Where(e => e.Grade == grade).ToList();
            return new RewardOption { Equipment = Rng.Pick(pool) };
        }

        /// <summary>run_settings.csv의 「앞말+희귀도」 가중치로 고름 (표에 없는 희귀도는 0).</summary>
        Rarity WeightedRarity(List<Rarity> available, string prefix)
        {
            var table = available.Select(r => (r, w: Db.Setting(prefix + Korean.Name(r), 0))).Where(t => t.w > 0).ToList();
            if (table.Count == 0) return available[Rng.Next(available.Count)];
            int total = table.Sum(t => t.w);
            int x = Rng.Next(total);
            foreach (var t in table) { if (x < t.w) return t.r; x -= t.w; }
            return table[0].r;
        }

        /// <summary>보상 고르기. optionIndex = -1이면 건너뛰기.</summary>
        public string TakeReward(int memberIndex, int optionIndex)
        {
            if (Phase != RunPhase.Reward) return L.T("지금은 보상을 고를 때가 아님");
            if (memberIndex < 0 || memberIndex >= Party.Count) return L.T("없는 캐릭터");
            if (Reward.Done[memberIndex]) return L.T("이미 골랐음");
            var options = Reward.Options[memberIndex];
            if (optionIndex < -1 || optionIndex >= options.Count) return L.T("없는 보상");

            var m = Party[memberIndex];
            if (optionIndex >= 0)
            {
                var o = options[optionIndex];
                if (o.Card != null) m.Deck.Add(o.Card.Id);
                else Equip(m, o.Equipment); // 같은 종류는 교체
                Log.Add(L.F("{0}: 보상 「{1}」", m.Def.Name, o.Name));
            }
            else Log.Add(L.F("{0}: 보상 건너뜀", m.Def.Name));
            Reward.Done[memberIndex] = true;
            if (Reward.AllDone) { Reward = null; Phase = RunPhase.ChooseNode; }
            return null;
        }

        // ================= 휴식 · 상점 =================

        /// <summary>휴식: 체력 30% 회복만 (쓰러진 사람은 없음: 전투에서 이기면 부활하므로).</summary>
        public string Rest()
        {
            if (Phase != RunPhase.Rest) return L.T("휴식 칸이 아님");
            int pct = Db.Setting("휴식_회복", 30);
            foreach (var m in Party) m.Hp = Math.Min(m.MaxHp, m.Hp + BattleCore.Percent(m.MaxHp, pct));
            Log.Add(L.F("휴식: 체력 {0}% 회복", pct));
            Phase = RunPhase.ChooseNode;
            return null;
        }

        public string LeaveShop()
        {
            if (Phase != RunPhase.Shop) return L.T("상점이 아님");
            Shop = null;
            Phase = RunPhase.ChooseNode;
            return null;
        }
    }
}
