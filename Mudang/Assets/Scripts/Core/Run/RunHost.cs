using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Core.Run
{
    public enum RunCommandType
    {
        VoteNode, Ready, VoteLeaveShop,
        BuyCard, SellCard, UpgradeCard, BuyEquipment, SellEquipment,
        UpgradeEquipment,
        TakeReward,
        PlayCard, EndTurn, Discard, Select,
    }

    /// <summary>
    /// 손님 → 방장 명령 하나. 숫자만 담는다 (A · B · C의 뜻은 종류마다 다름, 아래 만들기 함수 참고).
    /// </summary>
    [Serializable]
    public sealed class RunCommand
    {
        public RunCommandType Type;
        public int A = -1, B = -1, C = -1;
        public List<int> List = new List<int>();

        public static RunCommand VoteNode(int node) => new RunCommand { Type = RunCommandType.VoteNode, A = node };
        public static RunCommand Ready() => new RunCommand { Type = RunCommandType.Ready };
        public static RunCommand VoteLeaveShop() => new RunCommand { Type = RunCommandType.VoteLeaveShop };
        public static RunCommand BuyCard(int item) => new RunCommand { Type = RunCommandType.BuyCard, A = item };
        public static RunCommand SellCard(int member, int deckIndex) => new RunCommand { Type = RunCommandType.SellCard, A = member, B = deckIndex };
        /// <summary>path: 0 = A, 1 = B</summary>
        public static RunCommand UpgradeCard(int member, int deckIndex, int path) => new RunCommand { Type = RunCommandType.UpgradeCard, A = member, B = deckIndex, C = path };
        public static RunCommand BuyEquipment(int item, int member) => new RunCommand { Type = RunCommandType.BuyEquipment, A = item, B = member };
        public static RunCommand SellEquipment(int member, int slot) => new RunCommand { Type = RunCommandType.SellEquipment, A = member, B = slot };
        public static RunCommand UpgradeEquipment(int member, int slot) => new RunCommand { Type = RunCommandType.UpgradeEquipment, A = member, B = slot };
        public static RunCommand TakeReward(int member, int option) => new RunCommand { Type = RunCommandType.TakeReward, A = member, B = option };
        public static RunCommand PlayCard(int actor, int card, int target) => new RunCommand { Type = RunCommandType.PlayCard, A = actor, B = card, C = target };
        public static RunCommand EndTurn(int actor) => new RunCommand { Type = RunCommandType.EndTurn, A = actor };
        public static RunCommand Discard(int actor, IEnumerable<int> cards) => new RunCommand { Type = RunCommandType.Discard, A = actor, List = cards.ToList() };
        public static RunCommand Select(int card, int target) => new RunCommand { Type = RunCommandType.Select, A = card, B = target };
    }

    /// <summary>
    /// 협동 규칙 (방장 PC · 혼자 하기에서 씀). 판(RunState)과 전투(Battle)를 들고,
    /// 누가 보낸 명령인지 확인한 뒤 처리한다. 화면 · 네트워크와 상관없음.
    ///
    /// 확정 규칙 (결정 기록 D · 8단계):
    /// - 자리마다 주인이 있고 주인만 그 캐릭터를 조작. 주인이 나가면 방장이 대신 조작
    /// - 지도 칸: 사람당 1표, 모두 투표하면 정함 (동률이면 방장 표)
    /// - 상점: 각자 자기 캐릭터 것을 바로 사고팔기 · 강화. 공용 돈은 먼저 쓰는 사람이. 나가기만 투표 (과반, 동률이면 방장)
    /// - 휴식 · 전투 결과 「계속」: 모두 준비하면 (나간 사람은 빼고)
    /// - 다시 들어온 사람은 전투가 아닐 때 자기 캐릭터를 돌려받음. 처음 보는 사람은 주인이 나간 자리를 받음
    /// </summary>
    public sealed class RunHost
    {
        public const int HostPlayer = 0;
        public const int NoOwner = -1;

        public RunState Run { get; }
        public BattleCore Battle { get; private set; }

        public readonly int[] SlotOwner = { NoOwner, NoOwner, NoOwner };
        readonly string[] slotAuth = new string[3];         // 자리 주인의 계정 아이디 (다시 들어올 때 알아봄)
        public readonly List<int> Players = new List<int>(); // 지금 들어와 있는 사람
        readonly Dictionary<int, string> auth = new Dictionary<int, string>();
        readonly Dictionary<int, int> nodeVotes = new Dictionary<int, int>();
        readonly HashSet<int> ready = new HashSet<int>();
        readonly HashSet<int> leaveVotes = new HashSet<int>();
        int selectedCard = -1, selectedTarget = -1;

        /// <summary>판 · 전투가 바뀜 (화면 다시 그리기 · 손님에게 보내기).</summary>
        public event Action Changed;

        /// <summary>slotOwners: 자리 0 · 1 · 2의 주인 (혼자면 모두 0).</summary>
        public RunHost(RunState run, IList<int> slotOwners)
        {
            Run = run;
            for (int i = 0; i < 3; i++) SlotOwner[i] = i < slotOwners.Count ? slotOwners[i] : HostPlayer;
            foreach (var p in SlotOwner.Distinct()) Players.Add(p);
            if (!Players.Contains(HostPlayer)) Players.Insert(0, HostPlayer);
            EnsureBattle();
        }

        // ================= 사람 =================

        /// <summary>이 사람이 이 자리 캐릭터를 조작할 수 있는지.</summary>
        public bool Controls(int player, int slot)
        {
            if (slot < 0 || slot >= 3) return false;
            int owner = SlotOwner[slot];
            if (owner == player && Players.Contains(player)) return true;
            return player == HostPlayer && (owner == NoOwner || !Players.Contains(owner));
        }

        /// <summary>
        /// 들어온 사람 알리기 (계정 아이디 포함). 처음 판을 시작할 때의 사람도 한 번씩 부른다.
        /// 다시 들어온 사람이면 자기 자리를, 처음 보는 사람이면 주인이 나간 자리를 받는다 (전투 중이면 전투 뒤에).
        /// </summary>
        public void PlayerJoined(int player, string authId)
        {
            if (!Players.Contains(player)) Players.Add(player);
            if (!string.IsNullOrEmpty(authId)) auth[player] = authId;
            for (int i = 0; i < 3; i++)
                if (SlotOwner[i] == player && slotAuth[i] == null) slotAuth[i] = authId;
            GiveBackSlots();
            Changed?.Invoke();
        }

        public void PlayerLeft(int player)
        {
            if (player == HostPlayer) return;
            Players.Remove(player);
            nodeVotes.Remove(player);
            ready.Remove(player);
            leaveVotes.Remove(player);
            TryResolve();
            Changed?.Invoke();
        }

        void GiveBackSlots()
        {
            if (Battle != null) return; // 전투가 아닐 때만
            foreach (var p in Players.Where(p => p != HostPlayer))
            {
                if (!auth.TryGetValue(p, out var id)) continue;
                for (int i = 0; i < 3; i++)
                    if (slotAuth[i] == id && SlotOwner[i] != p && !Players.Contains(SlotOwner[i])) SlotOwner[i] = p;
            }
            // 처음 보는 사람: 자리가 하나도 없으면 주인이 나간 자리를 받음
            foreach (var p in Players.Where(p => p != HostPlayer && !SlotOwner.Contains(p)))
                for (int i = 0; i < 3; i++)
                    if (SlotOwner[i] == NoOwner || (!Players.Contains(SlotOwner[i]) && SlotOwner[i] != HostPlayer))
                    {
                        SlotOwner[i] = p;
                        slotAuth[i] = auth.TryGetValue(p, out var a) ? a : null;
                    }
        }

        // ================= 명령 =================

        public string Apply(int player, RunCommand c)
        {
            if (c == null) return L.T("빈 명령");
            if (!Players.Contains(player)) return L.T("방에 없는 사람");
            string error = Do(player, c);
            if (error == null)
            {
                if (c.Type != RunCommandType.Select) { selectedCard = -1; selectedTarget = -1; }
                EnsureBattle();
                TryResolve();
                Changed?.Invoke();
            }
            return error;
        }

        string Do(int p, RunCommand c)
        {
            var run = Run;
            switch (c.Type)
            {
                case RunCommandType.VoteNode:
                    if (run.Phase != RunPhase.ChooseNode) return L.T("지금은 칸을 고를 때가 아님");
                    if (!run.Choices().Any(n => n.Id == c.A)) return L.T("갈 수 없는 칸");
                    nodeVotes[p] = c.A;
                    return null;

                case RunCommandType.Ready:
                    if (run.Phase == RunPhase.Rest || (run.Phase == RunPhase.Battle && Battle != null && Battle.State != BattleState.Running))
                    {
                        if (!ready.Add(p)) ready.Remove(p); // 다시 누르면 취소
                        return null;
                    }
                    return L.T("지금은 준비할 때가 아님");

                case RunCommandType.VoteLeaveShop:
                    if (run.Phase != RunPhase.Shop) return L.T("상점이 아님");
                    if (!leaveVotes.Add(p)) leaveVotes.Remove(p);
                    return null;

                case RunCommandType.BuyCard:
                    if (run.Shop == null || c.A < 0 || c.A >= run.Shop.Items.Count) return L.T("없는 물건");
                    if (!ControlsMember(p, run.Shop.Items[c.A].MemberIndex)) return L.T("내 캐릭터 카드가 아님");
                    return run.BuyCard(c.A);
                case RunCommandType.SellCard:
                    if (!ControlsMember(p, c.A)) return L.T("내 캐릭터가 아님");
                    return run.SellCard(c.A, c.B);
                case RunCommandType.UpgradeCard:
                    if (!ControlsMember(p, c.A)) return L.T("내 캐릭터가 아님");
                    if (c.C != 0 && c.C != 1) return L.T("없는 갈래");
                    return run.UpgradeCard(c.A, c.B, c.C == 0 ? "A" : "B");
                case RunCommandType.BuyEquipment:
                    if (!ControlsMember(p, c.B)) return L.T("내 캐릭터가 아님");
                    return run.BuyEquipment(c.A, c.B);
                case RunCommandType.SellEquipment:
                    if (!ControlsMember(p, c.A)) return L.T("내 캐릭터가 아님");
                    if (!Enum.IsDefined(typeof(Data.EquipSlot), c.B)) return L.T("없는 장비 칸");
                    return run.SellEquipment(c.A, (Data.EquipSlot)c.B);
                case RunCommandType.UpgradeEquipment:
                    if (!ControlsMember(p, c.A)) return L.T("내 캐릭터가 아님");
                    if (!Enum.IsDefined(typeof(Data.EquipSlot), c.B)) return L.T("없는 장비 칸");
                    return run.UpgradeEquipment(c.A, (Data.EquipSlot)c.B);

                case RunCommandType.TakeReward:
                    if (!ControlsMember(p, c.A)) return L.T("내 캐릭터가 아님");
                    return run.TakeReward(c.A, c.B);

                case RunCommandType.PlayCard:
                case RunCommandType.EndTurn:
                case RunCommandType.Discard:
                {
                    if (Battle == null) return L.T("전투 중이 아님");
                    if (!(Battle.FindUnit(c.A) is AllyUnit actor)) return L.T("없는 캐릭터");
                    if (!Controls(p, actor.Slot)) return L.T("내 캐릭터가 아님");
                    if (c.Type == RunCommandType.PlayCard) return Battle.PlayCard(c.A, c.B, c.C >= 0 ? c.C : (int?)null);
                    if (c.Type == RunCommandType.EndTurn) return Battle.EndTurn(c.A);
                    if (c.List == null || c.List.Count > 20) return L.T("버릴 카드가 이상함");
                    return Battle.Discard(c.A, c.List);
                }

                case RunCommandType.Select:
                    if (Battle == null || !(Battle.CurrentActor is AllyUnit cur)) return L.T("전투 중이 아님");
                    if (!Controls(p, cur.Slot)) return L.T("내 차례가 아님");
                    if (c.A >= 0 && !cur.Hand.Any(x => x.InstanceId == c.A)) return L.T("손패에 없는 카드");
                    if (c.B >= 0 && Battle.FindUnit(c.B) == null) return L.T("없는 대상");
                    selectedCard = c.A;
                    selectedTarget = c.B;
                    return null;
            }
            return L.T("모르는 명령");
        }

        bool ControlsMember(int player, int memberIndex) =>
            memberIndex >= 0 && memberIndex < Run.Party.Count && Controls(player, Run.Party[memberIndex].Slot);

        // ================= 투표 · 준비 정리 =================

        void TryResolve()
        {
            var run = Run;
            if (run.Phase == RunPhase.ChooseNode && nodeVotes.Count > 0 && Players.All(nodeVotes.ContainsKey))
            {
                var counts = nodeVotes.Values.GroupBy(n => n).Select(g => (node: g.Key, n: g.Count())).ToList();
                int best = counts.Max(x => x.n);
                var top = counts.Where(x => x.n == best).Select(x => x.node).ToList();
                int pick = top.Count == 1 ? top[0]
                         : nodeVotes.TryGetValue(HostPlayer, out var hv) && top.Contains(hv) ? hv : top.Min();
                nodeVotes.Clear();
                run.Choose(pick);
                EnsureBattle();
            }
            if (Players.All(ready.Contains) && ready.Count > 0)
            {
                if (run.Phase == RunPhase.Rest) { ready.Clear(); run.Rest(); }
                else if (run.Phase == RunPhase.Battle && Battle != null && Battle.State != BattleState.Running)
                {
                    ready.Clear();
                    run.FinishBattle(Battle);
                    Battle = null;
                    GiveBackSlots(); // 전투 중에 다시 들어온 사람
                }
            }
            if (run.Phase == RunPhase.Shop && leaveVotes.Count > 0)
            {
                int n = Players.Count;
                bool majority = leaveVotes.Count * 2 > n;
                bool tieWithHost = leaveVotes.Count * 2 == n && leaveVotes.Contains(HostPlayer);
                if (majority || tieWithHost) { leaveVotes.Clear(); run.LeaveShop(); }
            }
            if (run.Phase != RunPhase.ChooseNode) nodeVotes.Clear();
            if (run.Phase != RunPhase.Shop) leaveVotes.Clear();
        }

        void EnsureBattle()
        {
            if (Run.Phase == RunPhase.Battle && Battle == null)
            {
                Battle = Run.CreateBattle();
                Battle.Start();
                ready.Clear();
            }
        }

        // ================= 보여 주기 =================

        public CoopSnap Coop() => new CoopSnap
        {
            Players = Players.ToList(),
            SlotOwner = SlotOwner.Select((o, i) => Controls(o, i) ? o : HostPlayer).ToList(),
            VotePlayers = nodeVotes.Keys.ToList(),
            VoteNodes = nodeVotes.Values.ToList(),
            Ready = ready.ToList(),
            LeaveVotes = leaveVotes.ToList(),
            SelectedCard = selectedCard,
            SelectedTarget = selectedTarget,
        };

        public RunView View()
        {
            var v = Run.ToView(Battle);
            v.Coop = Coop();
            return v;
        }
    }
}
