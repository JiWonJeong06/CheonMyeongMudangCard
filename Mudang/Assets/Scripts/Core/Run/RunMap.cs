using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;

namespace Mudang.Core.Run
{
    /// <summary>지도 칸 하나.</summary>
    public sealed class MapNode
    {
        public int Id;
        public int Floor;          // 1~12 = 일반 층, 13 = 강제 휴식, 14 = 보스
        public int Index;          // 그 층에서 왼쪽부터 몇 번째
        public int CountOnFloor;   // 그 층의 칸 수 (화면 배치용)
        public NodeType Type;
        public readonly List<int> Next = new List<int>();

        public bool IsSpecial => Type == NodeType.Elite || Type == NodeType.CardShop || Type == NodeType.EquipShop || Type == NodeType.Rest;
        public override string ToString() => $"{Floor}층 {Index + 1}번 {Korean.Name(Type)}";
    }

    /// <summary>한 장의 지도: 12층(층마다 2~4갈래) → 강제 휴식 → 보스.</summary>
    public sealed class RunMap
    {
        public readonly List<MapNode> Nodes = new List<MapNode>();
        public int Floors;

        public MapNode Get(int id) => Nodes[id];
        public IEnumerable<MapNode> OnFloor(int floor) => Nodes.Where(n => n.Floor == floor).OrderBy(n => n.Index);
        public MapNode RestNode => Nodes.First(n => n.Floor == Floors + 1);
        public MapNode BossNode => Nodes.First(n => n.Floor == Floors + 2);
    }

    /// <summary>
    /// 지도 무작위 생성. 기획 9장 · E 결정을 항상 지킨다:
    /// 첫 칸은 일반 전투 / 엘리트는 3 · 6 · 9 · 12층에만, 그 층엔 엘리트가 아닌 길도 함께 /
    /// 어느 길로 가도 카드 상점 · 장비 상점을 최소 1번씩 만남 / 상점 · 휴식 · 엘리트는 연달아 나오지 않음 (마지막 강제 휴식은 예외) /
    /// 12층 안에도 휴식 칸이 있음 / 이벤트 칸 없음.
    /// </summary>
    public static class MapGenerator
    {
        public static RunMap Generate(GameDatabase db, Rng rng)
        {
            for (int attempt = 0; attempt < 5000; attempt++)
            {
                var map = TryGenerate(db, rng);
                if (Validate(map, db) == null) return map;
            }
            throw new System.InvalidOperationException("지도를 만들지 못함 (run_settings.csv 비율을 확인)");
        }

        static RunMap TryGenerate(GameDatabase db, Rng rng)
        {
            int floors = db.Setting("지도_층수", 16);
            int min = db.Setting("지도_갈래_최소", 2), max = db.Setting("지도_갈래_최대", 4);
            var eliteFloors = EliteFloors(db);
            var map = new RunMap { Floors = floors };

            // 1) 층마다 칸
            var byFloor = new List<List<MapNode>>();
            for (int f = 1; f <= floors; f++)
            {
                // 첫 칸은 무조건 1개, 그다음 층부터 갈래 (2026-12-16 정지원)
                int count = f == 1 ? 1 : min + rng.Next(max - min + 1);
                var list = new List<MapNode>();
                for (int i = 0; i < count; i++)
                {
                    var n = new MapNode { Id = map.Nodes.Count, Floor = f, Index = i, CountOnFloor = count };
                    map.Nodes.Add(n); list.Add(n);
                }
                byFloor.Add(list);
            }
            var rest = new MapNode { Id = map.Nodes.Count, Floor = floors + 1, CountOnFloor = 1, Type = NodeType.Rest };
            map.Nodes.Add(rest);
            var boss = new MapNode { Id = map.Nodes.Count, Floor = floors + 2, CountOnFloor = 1, Type = NodeType.Boss };
            map.Nodes.Add(boss);

            // 2) 길: 위아래 층을 엇갈리지 않게 잇는다 (모든 칸이 들어오는 길 · 나가는 길을 가짐)
            for (int f = 0; f < floors - 1; f++)
            {
                var a = byFloor[f]; var b = byFloor[f + 1];
                int i = 0, j = 0;
                Link(a[0], b[0]);
                while (i < a.Count - 1 || j < b.Count - 1)
                {
                    int move;
                    if (i == a.Count - 1) move = 1;
                    else if (j == b.Count - 1) move = 0;
                    else move = rng.Next(3); // 0: 위 칸만, 1: 아래 칸만, 2: 둘 다
                    if (move != 1) i++;
                    if (move != 0) j++;
                    Link(a[i], b[j]);
                }
            }
            foreach (var n in byFloor[floors - 1]) Link(n, rest);
            Link(rest, boss);

            // 3) 칸 종류: 위층부터 차례로 정한다.
            //    seen[칸] = 그 칸까지 어느 길로 와도 이미 만난 상점 (1 = 카드 상점, 2 = 장비 상점)
            //    바로 앞 칸이 상점 · 휴식 · 엘리트면 이 칸은 일반 전투. 상점을 아직 못 만난 길은 끝이 가까울수록 상점이 잘 나옴.
            var weights = new (NodeType type, int w)[]
            {
                (NodeType.Battle, db.Setting("지도_일반", 55)), (NodeType.CardShop, db.Setting("지도_카드상점", 12)),
                (NodeType.EquipShop, db.Setting("지도_장비상점", 12)), (NodeType.Rest, db.Setting("지도_휴식", 10)),
            };
            var seen = new Dictionary<int, int>();
            var preds = new Dictionary<int, List<MapNode>>();
            foreach (var n in map.Nodes) preds[n.Id] = new List<MapNode>();
            foreach (var n in map.Nodes) foreach (var id in n.Next) preds[id].Add(n);

            for (int f = 1; f <= floors; f++)
            {
                var list = byFloor[f - 1];
                var free = new List<MapNode>(); // 앞 칸이 특수 칸이 아니라서 특수 칸이 될 수 있는 칸
                foreach (var n in list)
                {
                    n.Type = NodeType.Battle;
                    if (f > 1 && !preds[n.Id].Any(p => p.IsSpecial)) free.Add(n);
                }

                if (eliteFloors.Contains(f))
                {
                    // 엘리트 1 ~ (칸 수 - 1)개
                    var cand = free.ToList(); rng.Shuffle(cand);
                    int elites = System.Math.Min(cand.Count, 1 + rng.Next(list.Count - 1));
                    for (int k = 0; k < elites; k++) cand[k].Type = NodeType.Elite;
                }

                int floorsLeft = floors - f; // 이 층 다음에 남은 층 수
                foreach (var n in free.Where(x => x.Type == NodeType.Battle))
                {
                    int had = f == 1 ? 0 : preds[n.Id].Select(p => seen[p.Id]).Aggregate(3, (x, y) => x & y);
                    int need = 3 & ~had;
                    var table = weights.Select(t =>
                    {
                        int w = t.w;
                        int bit = t.type == NodeType.CardShop ? 1 : t.type == NodeType.EquipShop ? 2 : 0;
                        if (bit != 0 && (need & bit) != 0) w *= floorsLeft <= 3 ? 50 : floorsLeft <= 6 ? 4 : 2;
                        if (bit != 0 && (need & bit) == 0) w /= 3;
                        return (t.type, w);
                    }).ToArray();
                    n.Type = Weighted(rng, table);
                }

                foreach (var n in list)
                {
                    int had = f == 1 ? 0 : preds[n.Id].Select(p => seen[p.Id]).Aggregate(3, (x, y) => x & y);
                    int bit = n.Type == NodeType.CardShop ? 1 : n.Type == NodeType.EquipShop ? 2 : 0;
                    seen[n.Id] = had | bit;
                }
            }
            return map;
        }

        static void Link(MapNode a, MapNode b) { if (!a.Next.Contains(b.Id)) a.Next.Add(b.Id); }

        static NodeType Weighted(Rng rng, (NodeType type, int w)[] table)
        {
            int total = table.Sum(t => t.w);
            int r = rng.Next(total);
            foreach (var t in table) { if (r < t.w) return t.type; r -= t.w; }
            return table[0].type;
        }

        public static HashSet<int> EliteFloors(GameDatabase db)
        {
            var set = new HashSet<int>();
            var s = db.Settings.TryGetValue("지도_엘리트층", out var v) ? v : "4|8|12|16";
            foreach (var p in s.Split('|')) if (int.TryParse(p, out var f)) set.Add(f);
            return set;
        }

        /// <summary>규칙을 어기면 이유, 지키면 null. (테스트에서도 씀)</summary>
        public static string Validate(RunMap map, GameDatabase db)
        {
            int floors = map.Floors;
            var eliteFloors = EliteFloors(db);
            for (int f = 1; f <= floors; f++)
            {
                var list = map.OnFloor(f).ToList();
                if (f == 1 && list.Any(n => n.Type != NodeType.Battle)) return L.T("첫 칸이 일반 전투가 아님");
                if (f == 1 && list.Count != 1) return L.T("첫 칸이 1개가 아님");
                bool eliteFloor = eliteFloors.Contains(f);
                if (!eliteFloor && list.Any(n => n.Type == NodeType.Elite)) return L.F("{0}층에 엘리트", f);
                if (eliteFloor && (!list.Any(n => n.Type == NodeType.Elite) || list.All(n => n.Type == NodeType.Elite)))
                    return L.F("{0}층에 엘리트 길과 다른 길이 함께 있지 않음", f);
            }
            foreach (var n in map.Nodes.Where(n => n.Floor <= floors))
                foreach (var next in n.Next.Select(map.Get))
                    if (next.Floor <= floors && n.IsSpecial && next.IsSpecial) return L.F("{0} → {1}: 상점 · 휴식 · 엘리트가 연달아 나옴", n, next);
            if (!map.Nodes.Any(n => n.Floor <= floors && n.Type == NodeType.Rest)) return L.F("{0}층 안에 휴식 칸이 없음", floors);

            // 어느 길로 가도 상점을 만나는지: 「상점을 하나도 안 만나는 길」이 있는지 거꾸로 계산
            foreach (var shop in new[] { NodeType.CardShop, NodeType.EquipShop })
            {
                var avoid = new Dictionary<int, bool>(); // 이 칸에서 끝까지 상점 없이 갈 수 있나
                for (int f = floors; f >= 1; f--)
                    foreach (var n in map.OnFloor(f))
                    {
                        bool can = n.Type != shop && (f == floors || n.Next.Any(id => avoid[id]));
                        avoid[n.Id] = can;
                    }
                if (map.OnFloor(1).Any(n => avoid[n.Id])) return L.F("{0}을 안 만나는 길이 있음", Korean.Name(shop));
            }
            return null;
        }
    }
}
