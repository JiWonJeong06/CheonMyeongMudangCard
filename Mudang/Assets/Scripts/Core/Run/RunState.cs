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

        public int MaxHp => Def.MaxHp + EquipStats.Sum(Equipment.Values, "max_hp");
    }

    public enum RunPhase { ChooseNode, Battle, Reward, Shop, Rest, Won, Lost }

    /// <summary>보상 하나: 카드 또는 장비.</summary>
    public sealed class RewardOption
    {
        public CardDef Card;
        public EquipmentDef Equipment;
        public string Name => Card != null ? Card.Name : Equipment.Name;
    }

    /// <summary>전투 결과 보상: 공용 돈 · 옥구슬 + 캐릭터마다 3개 중 1개.</summary>
    public sealed class BattleReward
    {
        public string Grade;
        public int Gold, Jade, GoldStolen;
        public readonly List<List<RewardOption>> Options = new List<List<RewardOption>>(); // 파티 순서대로
        public readonly List<bool> Done = new List<bool>();
        public bool AllDone => Done.All(d => d);
    }

    /// <summary>
    /// 한 판 진행 (1장: 지도 12층 → 강제 휴식 → 보스). 규칙만 계산하고 화면 · 네트워크와 상관없다.
    /// 명령이 잘못되면 이유(글)를 돌려주고 아무것도 바꾸지 않는다. 성공하면 null.
    /// </summary>
    public sealed class RunState
    {
        public readonly GameDatabase Db;
        public readonly Rng Rng;
        public readonly RunMap Map;
        public readonly List<PartyMember> Party = new List<PartyMember>();
        public int Gold, Jade;
        public MapNode Current { get; private set; }
        public RunPhase Phase { get; private set; } = RunPhase.ChooseNode;
        public BattleReward Reward { get; private set; }
        public EncounterDef CurrentEncounter { get; private set; }
        public readonly List<string> Log = new List<string>();

        /// <summary>지나온 칸 (지도에 표시).</summary>
        public readonly List<int> Visited = new List<int>();

        readonly HashSet<string> usedElites = new HashSet<string>();
        string lastEncounter;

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
            Log.Add("판 시작");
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
            if (Phase != RunPhase.ChooseNode) return "지금은 칸을 고를 때가 아님";
            var node = Choices().FirstOrDefault(n => n.Id == nodeId);
            if (node == null) return "갈 수 없는 칸";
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
                    Phase = RunPhase.Shop; // 상점은 7단계에서. 지금은 「지나가기」만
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

        public BattleCore CreateBattle()
        {
            if (Phase != RunPhase.Battle) throw new InvalidOperationException("전투 칸이 아님");
            var setups = Party.Select(m => new AllySetup
            {
                CharacterId = m.Def.Id, Slot = m.Slot, Hp = m.Hp, DeckCardIds = m.Deck.ToList(),
                Equipment = m.Equipment.Values.ToList(),
            }).ToList();
            return new BattleCore(Db, setups, CurrentEncounter.EnemyIds, Rng.Next(int.MaxValue));
        }

        /// <summary>끝난 전투를 판에 반영: 체력, 돈 · 옥구슬, 보상 만들기.</summary>
        public string FinishBattle(BattleCore battle)
        {
            if (Phase != RunPhase.Battle) return "전투 중이 아님";
            if (battle.State == BattleState.Running) return "전투가 아직 안 끝남";

            foreach (var m in Party)
            {
                var a = battle.Allies.First(x => x.Def.Id == m.Def.Id);
                m.Hp = a.Hp;
            }

            if (battle.State == BattleState.Lost)
            {
                Phase = RunPhase.Lost;
                Log.Add("전멸 — 판 끝");
                return null;
            }

            foreach (var m in Party)
            {
                int heal = EquipStats.Sum(m.Equipment.Values, "heal_after_battle");
                if (heal > 0) m.Hp = Math.Min(m.MaxHp, m.Hp + heal);
            }

            if (Current.Type == NodeType.Boss)
            {
                Phase = RunPhase.Won;
                Log.Add("보스 처치 — 판 클리어!");
                return null;
            }

            var grade = battle.Grade;
            var (gold, jade) = Db.BattleRewards.TryGetValue(grade, out var v) ? v : (0, 0);
            int stolen = Math.Min(Gold + gold, battle.GoldStolen);
            Gold += gold - stolen;
            Jade += jade;
            Reward = new BattleReward { Grade = grade, Gold = gold, Jade = jade, GoldStolen = stolen };
            bool elite = Current.Type == NodeType.Elite;
            foreach (var m in Party)
            {
                Reward.Options.Add(MakeOffer(m, elite));
                Reward.Done.Add(false);
            }
            Log.Add($"승리: 성적 {grade}, 돈 +{gold}" + (stolen > 0 ? $" (도둑맞음 -{stolen})" : "") + $", 옥구슬 +{jade}");
            Phase = RunPhase.Reward;
            return null;
        }

        // ================= 보상 =================

        List<RewardOption> MakeOffer(PartyMember m, bool elite)
        {
            int count = Db.Setting("보상_고를수", 3);
            int equipChance = Db.Setting("보상_장비확률", 20);
            var list = new List<RewardOption>();
            for (int tries = 0; list.Count < count && tries < 50; tries++)
            {
                RewardOption o = Rng.Next(100) < equipChance
                    ? PickEquipment(m, elite, list)
                    : PickCard(m, elite, list);
                if (o != null) list.Add(o);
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
            if (elite)
            {
                var high = pool.Where(c => c.Rarity >= Rarity.Rare).ToList();
                if (high.Count > 0) pool = high; // 「임시」 고유 · 공통 카드가 아직 전부 일반이라 지금은 아무 카드나 나옴
            }
            else
            {
                var rarity = WeightedRarity(pool.Select(c => c.Rarity).Distinct().ToList(), "보상_카드_");
                pool = pool.Where(c => c.Rarity == rarity).ToList();
            }
            return pool.Count == 0 ? null : new RewardOption { Card = Rng.Pick(pool) };
        }

        RewardOption PickEquipment(PartyMember m, bool elite, List<RewardOption> taken)
        {
            var pool = Db.Equipment.Values.Where(e => !taken.Any(t => t.Equipment == e)
                                                      && !m.Equipment.Values.Contains(e)).ToList();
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
            if (Phase != RunPhase.Reward) return "지금은 보상을 고를 때가 아님";
            if (memberIndex < 0 || memberIndex >= Party.Count) return "없는 캐릭터";
            if (Reward.Done[memberIndex]) return "이미 골랐음";
            var options = Reward.Options[memberIndex];
            if (optionIndex < -1 || optionIndex >= options.Count) return "없는 보상";

            var m = Party[memberIndex];
            if (optionIndex >= 0)
            {
                var o = options[optionIndex];
                if (o.Card != null) m.Deck.Add(o.Card.Id);
                else
                {
                    // 같은 종류는 교체. 최대 체력이 바뀌면 체력도 같이
                    int oldMax = m.MaxHp;
                    m.Equipment[o.Equipment.Slot] = o.Equipment;
                    int diff = m.MaxHp - oldMax;
                    m.Hp = Math.Max(1, Math.Min(m.MaxHp, m.Hp + Math.Max(0, diff)));
                }
                Log.Add($"{m.Def.Name}: 보상 「{o.Name}」");
            }
            else Log.Add($"{m.Def.Name}: 보상 건너뜀");
            Reward.Done[memberIndex] = true;
            if (Reward.AllDone) { Reward = null; Phase = RunPhase.ChooseNode; }
            return null;
        }

        // ================= 휴식 · 상점 =================

        /// <summary>휴식: 체력 30% 회복만 (쓰러진 사람은 없음: 전투에서 이기면 부활하므로).</summary>
        public string Rest()
        {
            if (Phase != RunPhase.Rest) return "휴식 칸이 아님";
            int pct = Db.Setting("휴식_회복", 30);
            foreach (var m in Party) m.Hp = Math.Min(m.MaxHp, m.Hp + BattleCore.Percent(m.MaxHp, pct));
            Log.Add($"휴식: 체력 {pct}% 회복");
            Phase = RunPhase.ChooseNode;
            return null;
        }

        /// <summary>상점 떠나기 (상점 화면은 7단계).</summary>
        public string LeaveShop()
        {
            if (Phase != RunPhase.Shop) return "상점이 아님";
            Phase = RunPhase.ChooseNode;
            return null;
        }
    }
}
