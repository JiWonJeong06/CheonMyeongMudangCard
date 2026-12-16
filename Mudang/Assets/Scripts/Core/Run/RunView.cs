using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Core.Run
{
    // 방장 → 손님: 판 전체 모습. 손님 PC는 이걸로 「보기용 판」을 만들어 화면에 그린다.

    [Serializable]
    public sealed class RewardSnap
    {
        public string Grade = "";
        public int Jade, Cloth, Coins, JadeStolen;
        public List<OptionList> Options = new List<OptionList>();
        public List<bool> Done = new List<bool>();
    }

    [Serializable]
    public sealed class OptionList
    {
        public List<string> Cards = new List<string>();      // 카드 아이디 또는 ""
        public List<string> Equipment = new List<string>();  // 장비 아이디 또는 ""
    }

    [Serializable]
    public sealed class ShopSnap
    {
        public int Type;
        public List<string> Cards = new List<string>();
        public List<string> Equipment = new List<string>();
        public List<int> Members = new List<int>();
        public List<int> Prices = new List<int>();
        public List<bool> Sold = new List<bool>();
    }

    /// <summary>멀티 정보: 자리 주인 · 투표 · 준비 · 지금 차례인 사람이 집은 카드.</summary>
    [Serializable]
    public sealed class CoopSnap
    {
        public List<int> Players = new List<int>();
        public List<int> SlotOwner = new List<int>();   // 자리 0 · 1 · 2의 주인 (나간 사람이면 방장이 조작)
        public List<int> VotePlayers = new List<int>();
        public List<int> VoteNodes = new List<int>();
        public List<int> Ready = new List<int>();
        public List<int> LeaveVotes = new List<int>();
        public int SelectedCard = -1, SelectedTarget = -1;
    }

    [Serializable]
    public sealed class RunView
    {
        public RunSaveData Save = new RunSaveData();
        public int Phase;
        public string Encounter = "";
        public bool HasReward, HasShop, HasBattle;
        public RewardSnap Reward = new RewardSnap();
        public ShopSnap Shop = new ShopSnap();
        public BattleSnapshot Battle = new BattleSnapshot();
        public CoopSnap Coop = new CoopSnap();
        public List<string> Log = new List<string>();
    }

    public sealed partial class RunState
    {
        /// <summary>판 모습 (저장과 달리 어느 때나 만들 수 있음).</summary>
        public RunView ToView(BattleCore battle)
        {
            var v = new RunView
            {
                Save = SaveData(), Phase = (int)Phase, Encounter = CurrentEncounter?.Id ?? "",
                Log = Log.Skip(Math.Max(0, Log.Count - 20)).ToList(),
            };
            if (Reward != null)
            {
                v.HasReward = true;
                v.Reward = new RewardSnap { Grade = Reward.Grade, Jade = Reward.Jade, Cloth = Reward.Cloth, Coins = Reward.Coins, JadeStolen = Reward.JadeStolen, Done = Reward.Done.ToList() };
                foreach (var list in Reward.Options)
                    v.Reward.Options.Add(new OptionList
                    {
                        Cards = list.Select(o => o.Card?.Id ?? "").ToList(),
                        Equipment = list.Select(o => o.Equipment?.Id ?? "").ToList(),
                    });
            }
            if (Shop != null)
            {
                v.HasShop = true;
                v.Shop = new ShopSnap
                {
                    Type = (int)Shop.Type,
                    Cards = Shop.Items.Select(i => i.Card?.Id ?? "").ToList(),
                    Equipment = Shop.Items.Select(i => i.Equipment?.Id ?? "").ToList(),
                    Members = Shop.Items.Select(i => i.MemberIndex).ToList(),
                    Prices = Shop.Items.Select(i => i.Price).ToList(),
                    Sold = Shop.Items.Select(i => i.Sold).ToList(),
                };
            }
            if (battle != null) { v.HasBattle = true; v.Battle = battle.Snapshot(); }
            return v;
        }

        RunSaveData SaveData()
        {
            var d = new RunSaveData
            {
                NextSeed = 0, Jade = Jade, Cloth = Cloth, Coins = Coins, RunId = RunId, CurrentNode = Current?.Id ?? -1, Visited = Visited.ToList(),
                UsedElites = new List<string>(), LastEncounter = "", Floors = Map.Floors,
            };
            foreach (var m in Party)
                d.Party.Add(new MemberSave { CharacterId = m.Def.Id, Slot = m.Slot, Hp = m.Hp, Deck = m.Deck.ToList(), Equipment = m.Equipment.Values.Select(e => e.Id).ToList() });
            foreach (var n in Map.Nodes)
                d.Nodes.Add(new NodeSave { Floor = n.Floor, Index = n.Index, Count = n.CountOnFloor, Type = (int)n.Type, Next = n.Next.ToList() });
            return d;
        }

        /// <summary>보기용 판 (손님 PC). 명령을 넣지 말 것. 모양이 이상하면 null과 이유.</summary>
        public static RunState FromView(GameDatabase db, RunView v, out BattleCore battle, out string error)
        {
            battle = null;
            if (v == null || v.Save == null) { error = L.T("빈 판"); return null; }
            if (v.Phase < 0 || v.Phase > (int)RunPhase.Lost) { error = L.T("단계가 이상함"); return null; }
            // 끝난 판 · 보스 칸도 보여 줘야 하므로 저장 검사의 「이미 끝난 판」은 피해 감
            int current = v.Save.CurrentNode;
            v.Save.CurrentNode = -1;
            var run = FromSave(db, v.Save, out error);
            v.Save.CurrentNode = current;
            if (run == null) return null;
            if (current < -1 || current >= run.Map.Nodes.Count) { error = L.T("지금 칸이 이상함"); return null; }
            try
            {
                run.Current = current >= 0 ? run.Map.Get(current) : null;
                run.Phase = (RunPhase)v.Phase;
                run.IsMirror = true;
                run.Log.Clear();
                run.Log.AddRange(v.Log);
                if (!string.IsNullOrEmpty(v.Encounter)) run.CurrentEncounter = db.Encounters.FirstOrDefault(e => e.Id == v.Encounter);
                if (v.HasReward)
                {
                    var r = new BattleReward { Grade = v.Reward.Grade, Jade = v.Reward.Jade, Cloth = v.Reward.Cloth, Coins = v.Reward.Coins, JadeStolen = v.Reward.JadeStolen };
                    foreach (var o in v.Reward.Options)
                        r.Options.Add(o.Cards.Select((c, i) => c != ""
                            ? new RewardOption { Card = db.GetCard(c) ?? throw new ArgumentException(c) }
                            : new RewardOption { Equipment = db.GetEquipment(o.Equipment[i]) ?? throw new ArgumentException(o.Equipment[i]) }).ToList());
                    r.Done.AddRange(v.Reward.Done);
                    if (r.Options.Count != run.Party.Count || r.Done.Count != run.Party.Count) throw new ArgumentException("보상 수");
                    run.Reward = r;
                }
                if (v.HasShop)
                {
                    var s = new ShopState { Type = (NodeType)v.Shop.Type };
                    for (int i = 0; i < v.Shop.Prices.Count; i++)
                        s.Items.Add(new ShopItem
                        {
                            Card = v.Shop.Cards[i] != "" ? db.GetCard(v.Shop.Cards[i]) ?? throw new ArgumentException(v.Shop.Cards[i]) : null,
                            Equipment = v.Shop.Equipment[i] != "" ? db.GetEquipment(v.Shop.Equipment[i]) ?? throw new ArgumentException(v.Shop.Equipment[i]) : null,
                            MemberIndex = v.Shop.Members[i], Price = v.Shop.Prices[i], Sold = v.Shop.Sold[i],
                        });
                    run.Shop = s;
                }
                if (v.HasBattle) battle = BattleCore.FromSnapshot(db, v.Battle);
            }
            catch (Exception e) when (e is ArgumentException || e is KeyNotFoundException || e is IndexOutOfRangeException || e is ArgumentOutOfRangeException || e is NullReferenceException)
            {
                error = L.T("판 모습이 이상함: ") + e.Message;
                battle = null;
                return null;
            }
            error = null;
            return run;
        }

        /// <summary>손님 PC의 보기용 판이면 true.</summary>
        public bool IsMirror { get; private set; }
    }
}
