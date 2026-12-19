using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;

namespace Mudang.Core.Run
{
    // 저장 파일 모양 (Unity JsonUtility로 글로 바꿈). 칸 · 덱 · 장비는 아이디로만 저장한다.

    [Serializable]
    public sealed class RunSaveData
    {
        public int Version = RunState.SaveVersion;
        public string Game = "mudang";
        public int NextSeed;
        public int Coins, Cloth, RunId;
        public RunRecord Record = new RunRecord();
        public int CurrentNode = -1;
        public List<int> Visited = new List<int>();
        public List<string> UsedElites = new List<string>();
        public string LastEncounter = "";
        public int Floors;
        public List<MemberSave> Party = new List<MemberSave>();
        public List<NodeSave> Nodes = new List<NodeSave>();
    }

    [Serializable]
    public sealed class MemberSave
    {
        public string CharacterId;
        public int Slot, Hp;
        public List<string> Deck = new List<string>();
        public List<string> Equipment = new List<string>();
        public ShinLevels Shin = new ShinLevels(); // 신내림 (판을 시작할 때 정한 값)
    }

    [Serializable]
    public sealed class NodeSave
    {
        public int Floor, Index, Count, Type;
        public List<int> Next = new List<int>();
    }

    /// <summary>
    /// 저장 · 불러오기. 저장은 칸을 고르는 때(= 전투 · 상점 · 휴식을 마친 뒤)에만 한다
    /// → 「마지막으로 클리어한 라운드까지 저장」.
    /// 불러올 때는 파일을 믿지 않고 아이디 · 숫자를 모두 확인한다 (깨지거나 고친 파일은 거절).
    /// </summary>
    public sealed partial class RunState
    {
        public const int SaveVersion = 3; // 2: 돈 → 옥구슬 · 오색천 · 엽전, 장비 강화 / 3: 옥구슬 → 엽전, 영력 기록, 카드 390장

        public bool CanSave => Phase == RunPhase.ChooseNode;

        public RunSaveData ToSave()
        {
            if (!CanSave) throw new InvalidOperationException("칸을 고를 때만 저장");
            // 저장한 씨앗으로 지금 판의 난수도 다시 시작 → 이어 하기 · 전투 다시하기가 지금 판과 똑같이 흘러감 (2026-12-16)
            int seed = Rng.Next(int.MaxValue);
            Rng = new Rng(seed);
            var d = new RunSaveData
            {
                NextSeed = seed, Coins = Coins, Cloth = Cloth, RunId = RunId, Record = Record.Copy(),
                CurrentNode = Current?.Id ?? -1, Visited = Visited.ToList(),
                UsedElites = usedElites.ToList(), LastEncounter = lastEncounter ?? "", Floors = Map.Floors,
            };
            foreach (var m in Party)
                d.Party.Add(new MemberSave
                {
                    CharacterId = m.Def.Id, Slot = m.Slot, Hp = m.Hp, Deck = m.Deck.ToList(),
                    Equipment = m.Equipment.Values.Select(e => e.Id).ToList(), Shin = m.Shin.Copy(),
                });
            foreach (var n in Map.Nodes)
                d.Nodes.Add(new NodeSave { Floor = n.Floor, Index = n.Index, Count = n.CountOnFloor, Type = (int)n.Type, Next = n.Next.ToList() });
            return d;
        }

        /// <summary>저장 파일 → 판. 잘못되면 null과 이유.</summary>
        public static RunState FromSave(GameDatabase db, RunSaveData d, out string error)
        {
            error = Check(db, d);
            if (error != null) return null;

            var map = new RunMap { Floors = d.Floors };
            for (int i = 0; i < d.Nodes.Count; i++)
            {
                var s = d.Nodes[i];
                var n = new MapNode { Id = i, Floor = s.Floor, Index = s.Index, CountOnFloor = s.Count, Type = (NodeType)s.Type };
                n.Next.AddRange(s.Next);
                map.Nodes.Add(n);
            }
            var run = new RunState(db, new Rng(d.NextSeed), map) { Coins = d.Coins, Cloth = d.Cloth, RunId = d.RunId, Record = d.Record?.Copy() ?? new RunRecord() };
            foreach (var s in d.Party)
            {
                var m = new PartyMember { Def = db.Characters[s.CharacterId], Slot = s.Slot };
                m.Deck.AddRange(s.Deck);
                foreach (var id in s.Equipment) { var e = db.GetEquipment(id); m.Equipment[e.Slot] = e; }
                m.Shin = db.CleanShin(s.Shin);
                m.ShinHp = db.ShinValue(m.Shin, "hp");
                m.Hp = Math.Min(s.Hp, m.MaxHp);
                run.Party.Add(m);
            }
            run.Record.Fit(run);
            run.Visited.AddRange(d.Visited);
            run.Current = d.CurrentNode >= 0 ? map.Get(d.CurrentNode) : null;
            run.usedElites = new HashSet<string>(d.UsedElites);
            run.lastEncounter = d.LastEncounter;
            run.Phase = RunPhase.ChooseNode;
            run.Log.Add(L.T("저장한 판 이어하기"));
            return run;
        }

        static string Check(GameDatabase db, RunSaveData d)
        {
            if (d == null) return L.T("빈 파일");
            if (d.Game != "mudang") return L.T("이 게임의 저장 파일이 아님");
            if (d.Version != SaveVersion) return L.F("저장 형식이 다름 (파일 {0}, 게임 {1})", d.Version, SaveVersion);
            if (d.Coins < 0 || d.Cloth < 0) return L.T("엽전 · 오색천이 음수");
            if (d.Floors < 1 || d.Floors > 50) return L.T("층 수가 이상함");
            if (d.Nodes == null || d.Nodes.Count < 3 || d.Nodes.Count > 500) return L.T("지도가 이상함");
            for (int i = 0; i < d.Nodes.Count; i++)
            {
                var n = d.Nodes[i];
                if (n == null || n.Next == null) return L.T("지도 칸이 비어 있음");
                if (n.Type < 0 || n.Type > (int)NodeType.Rest) return L.T("지도 칸 종류가 이상함");
                if (n.Floor < 1 || n.Floor > d.Floors + 2) return L.T("지도 층이 이상함");
                foreach (var next in n.Next)
                    if (next < 0 || next >= d.Nodes.Count || d.Nodes[next].Floor != n.Floor + 1) return L.T("지도 길이 이상함");
            }
            if (d.Nodes.Count(n => n.Floor == d.Floors + 2 && n.Type == (int)NodeType.Boss) != 1) return L.T("보스 칸이 없음");
            if (d.CurrentNode < -1 || d.CurrentNode >= d.Nodes.Count) return L.T("지금 칸이 이상함");
            if (d.CurrentNode >= 0 && d.Nodes[d.CurrentNode].Type == (int)NodeType.Boss) return L.T("이미 끝난 판");
            if (d.Visited == null || d.Visited.Any(v => v < 0 || v >= d.Nodes.Count)) return L.T("지나온 칸이 이상함");
            if (d.Party == null || d.Party.Count < 1 || d.Party.Count > 3) return L.T("파티 인원이 이상함");
            if (d.Party.Select(p => p?.Slot ?? -1).Distinct().Count() != d.Party.Count) return L.T("파티 자리가 겹침");
            foreach (var m in d.Party)
            {
                if (m == null || m.CharacterId == null || !db.Characters.ContainsKey(m.CharacterId)) return L.T("없는 캐릭터");
                if (m.Slot < 0 || m.Slot > 2) return L.T("파티 자리가 이상함");
                if (m.Hp < 0 || m.Hp > 10000) return L.T("체력이 이상함");
                if (m.Deck == null || m.Deck.Count == 0 || m.Deck.Count > 500) return L.T("덱이 이상함");
                foreach (var id in m.Deck) if (id == null || db.GetCard(id) == null) return L.F("없는 카드 「{0}」", id);
                if (m.Equipment == null) return L.T("장비가 이상함");
                foreach (var id in m.Equipment) if (id == null || db.GetEquipment(id) == null) return L.F("없는 장비 「{0}」", id);
                if (m.Equipment.Select(id => db.GetEquipment(id).Slot).Distinct().Count() != m.Equipment.Count) return L.T("같은 종류 장비가 둘");
            }
            if (d.Party.Select(p => p.CharacterId).Distinct().Count() != d.Party.Count) return L.T("같은 캐릭터가 둘");
            return null;
        }
    }
}
