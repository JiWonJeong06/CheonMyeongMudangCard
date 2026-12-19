using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Run
{
    /// <summary>
    /// 판 밖 진행 (이 PC에만, 21_재화_영력_해금 2026-12-19 정지원): 캐릭터마다 영력(숙련도) · 해금 퀘스트.
    /// 판 밖 재화는 없음. 영력 레벨마다 영력 포인트 1 (스탯), 5 · 10 · 20 · 25레벨에 영력 포인트+ 1 (패시브 · 궁극기 단계).
    /// 포인트는 언제든 무료로 초기화. 기본 캐릭터(박규혁 · 하영 · 한주원) 말고는 퀘스트를 깨면 열림.
    /// 파일은 믿지 않고 고쳐 읽는다 (음수 · 없는 아이디는 버림).
    /// </summary>
    [Serializable]
    public sealed class MetaData
    {
        public const int MaxLevel = 30;
        public const int MaxScore = 99999999;
        public static readonly int[] PlusLevels = { 5, 10, 20, 25 };
        const int KeepRuns = 30;

        public int Version = 2;
        public string Game = "mudang";
        public List<string> Unlocked = new List<string>();
        /// <summary>영력을 이미 받은 판 번호 (같은 판을 두 번 받지 않게).</summary>
        public List<int> AwardedRuns = new List<int>();
        public List<HeroSave> Heroes = new List<HeroSave>();
        /// <summary>해금 퀘스트용 누적 (이 PC 기준).</summary>
        public int Normals, Elites, GuardianBlocked;

        [Serializable]
        public sealed class HeroSave
        {
            public string Id;
            public int Score;
            /// <summary>영력 포인트로 올린 스탯 · 영력 포인트+로 올린 패시브 · 궁극기 단계.</summary>
            public ShinLevels Levels = new ShinLevels();
            /// <summary>이 캐릭터로 처음 클리어한 장 (첫 클리어 +100).</summary>
            public List<int> Cleared = new List<int>();
        }

        // ================= 영력 =================

        /// <summary>N레벨이 되는 데 필요한 점수 (200 + 24 × (N − 1), 임시).</summary>
        public static int Need(int level) => 200 + 24 * (level - 1);

        public static int LevelOf(int score)
        {
            int lv = 0;
            long sum = 0;
            while (lv < MaxLevel && score >= sum + Need(lv + 1)) { sum += Need(lv + 1); lv++; }
            return lv;
        }

        /// <summary>지금 레벨 안에서 쌓은 점수 · 다음 레벨까지 필요한 점수 (최대 레벨이면 need = 0).</summary>
        public static (int have, int need) LevelProgress(int score)
        {
            int lv = LevelOf(score);
            long sum = 0;
            for (int i = 1; i <= lv; i++) sum += Need(i);
            return lv >= MaxLevel ? ((int)(score - sum), 0) : ((int)(score - sum), Need(lv + 1));
        }

        public static int PlusOf(int level) => PlusLevels.Count(l => level >= l);

        HeroSave Hero(string id) => Heroes.FirstOrDefault(h => h.Id == id);
        HeroSave HeroOrNew(string id)
        {
            var h = Hero(id);
            if (h == null) Heroes.Add(h = new HeroSave { Id = id });
            return h;
        }

        public int Score(string id) => Hero(id)?.Score ?? 0;
        public int Level(string id) => LevelOf(Score(id));

        /// <summary>그 캐릭터의 단계 (없으면 모두 0).</summary>
        public ShinLevels ShinOf(string id) => Hero(id)?.Levels?.Copy() ?? new ShinLevels();

        static bool IsPlus(string key) => key == "passive" || key == "ult";

        /// <summary>쓴 영력 포인트 · 쓴 영력 포인트+.</summary>
        public (int points, int plus) Spent(GameDatabase db, string id)
        {
            var s = ShinOf(id);
            int points = 0, plus = 0;
            foreach (var key in ShinLevels.Keys)
                for (int lv = 0; lv < s.Get(key); lv++)
                {
                    int cost = db.ShinPrice(key, lv) ?? 0;
                    if (IsPlus(key)) plus += cost; else points += cost;
                }
            return (points, plus);
        }

        /// <summary>남은 영력 포인트 · 영력 포인트+.</summary>
        public (int points, int plus) Free(GameDatabase db, string id)
        {
            int lv = Level(id);
            var (p, q) = Spent(db, id);
            return (lv - p, PlusOf(lv) - q);
        }

        /// <summary>한 단계 올리기 (해금한 캐릭터만). 스탯은 영력 포인트, 패시브 · 궁극기는 영력 포인트+. 성공하면 null, 아니면 이유.</summary>
        public string BuyShin(GameDatabase db, string id, string key)
        {
            if (!IsUnlocked(db, id)) return L.T("해금한 캐릭터만 올릴 수 있음");
            var cur = ShinOf(id);
            int lv = cur.Get(key);
            var price = db.ShinPrice(key, lv);
            if (price == null) return L.T("더 올릴 수 없음");
            var (points, plus) = Free(db, id);
            if (IsPlus(key) ? plus < price.Value : points < price.Value)
                return IsPlus(key) ? L.F("영력 포인트+가 모자람 (필요 {0}, 있음 {1})", price.Value, plus)
                                   : L.F("영력 포인트가 모자람 (필요 {0}, 있음 {1})", price.Value, points);
            cur.Set(key, lv + 1);
            HeroOrNew(id).Levels = cur;
            return null;
        }

        /// <summary>포인트 초기화 (무료): 스탯 · 패시브 · 궁극기 단계를 모두 0으로.</summary>
        public void ResetPoints(string id)
        {
            var h = Hero(id);
            if (h != null) h.Levels = new ShinLevels();
        }

        // ================= 해금 =================

        public static HeroInfo Info(GameDatabase db, string id) => db.HeroInfos.FirstOrDefault(c => c.Id == id);

        public bool IsUnlocked(GameDatabase db, string id)
        {
            var info = Info(db, id);
            return info != null && !info.Upcoming && db.Characters.ContainsKey(id) && (info.Default || Unlocked.Contains(id));
        }

        /// <summary>해금 퀘스트 진행 (지금 · 목표). 한 판 안에서 이뤄야 하는 퀘스트는 0 / 1.</summary>
        public (int have, int need) QuestProgress(GameDatabase db, string id)
        {
            if (IsUnlocked(db, id)) return (1, 1);
            switch (id)
            {
                case "choi_hwanjo": return (Math.Min(Elites, 15), 15);
                case "lee_ara": return (Math.Min(Normals, 50), 50);
                case "baek_jinman": return (Math.Min(GuardianBlocked, 5000), 5000);
                case "an_donggi": return (Math.Min(Heroes.Count(h => LevelOf(h.Score) >= 3), 5), 5);
                default: return (0, 1);
            }
        }

        /// <summary>
        /// 판이 끝난 뒤 (이기든 지든): 내가 조종한 캐릭터만 영력 점수, 퀘스트 누적, 해금 확인.
        /// 받았으면 (얻은 점수 합, 새로 연 캐릭터), 이미 받은 판이면 null.
        /// </summary>
        public (int score, List<string> unlocked)? ApplyRun(GameDatabase db, int runId, RunRecord rec, IList<AttackKind> kinds, Func<int, bool> mine)
        {
            if (runId == 0 || rec == null || AwardedRuns.Contains(runId)) return null;
            AwardedRuns.Add(runId);
            while (AwardedRuns.Count > KeepRuns) AwardedRuns.RemoveAt(0);

            int gained = 0;
            int n = Math.Min(rec.Heroes?.Count ?? 0, Math.Min(rec.Score?.Count ?? 0, rec.Downed?.Count ?? 0));
            for (int i = 0; i < n; i++)
            {
                if (!mine(i) || !db.Characters.ContainsKey(rec.Heroes[i])) continue;
                var h = HeroOrNew(rec.Heroes[i]);
                int add = Math.Max(0, rec.Score[i]);
                if (rec.ClearedChapter > 0 && !h.Cleared.Contains(rec.ClearedChapter))
                {
                    h.Cleared.Add(rec.ClearedChapter);
                    add += RunRecord.Mult(rec.ClearedChapter, RunRecord.FirstClearBonus);
                }
                h.Score = (int)Math.Min(MaxScore, (long)h.Score + add);
                gained += add;
            }
            Normals = Sat(Normals, rec.Normals);
            Elites = Sat(Elites, rec.Elites);
            GuardianBlocked = Sat(GuardianBlocked, rec.GuardianBlocked);

            // 한 판 안에서 이뤄야 하는 퀘스트
            var opened = new List<string>();
            int At(string id) => rec.Heroes == null ? -1 : rec.Heroes.IndexOf(id);
            bool ClearedWithout(string who) { int i = At(who); return i >= 0 && i < n && mine(i) && !rec.Downed[i] && rec.ClearedChapter >= 1; }
            void Open(string id, bool ok) { if (ok && Info(db, id) != null && !Info(db, id).Upcoming && !IsUnlocked(db, id) && db.Characters.ContainsKey(id)) { Unlocked.Add(id); opened.Add(id); } }
            Open("shin_jihyun", ClearedWithout("park_gyuhyuk"));
            Open("im_hoon", ClearedWithout("shin_jihyun"));
            Open("sim_yeore", rec.ClearedChapter >= 1 && rec.Chapter == 1 && rec.AllS);
            Open("sodam", rec.ClearedChapter >= 4 && At("han_juwon") >= 0);
            Open("gu_yeonghyeok", rec.ClearedChapter >= 4 && At("han_juwon") >= 0);
            Open("choi_rang", rec.ClearedChapter >= 3 && kinds != null && kinds.Count > 0 && kinds.All(k => k == AttackKind.Magic));
            opened.AddRange(CheckCounters(db));
            return (gained, opened);
        }

        /// <summary>누적 퀘스트 확인 (엘리트 · 일반 전투 · 막은 피해 · 영력 레벨). 새로 연 캐릭터.</summary>
        public List<string> CheckCounters(GameDatabase db)
        {
            var opened = new List<string>();
            foreach (var id in new[] { "choi_hwanjo", "lee_ara", "baek_jinman", "an_donggi" })
            {
                var info = Info(db, id);
                if (info == null || info.Upcoming || IsUnlocked(db, id) || !db.Characters.ContainsKey(id)) continue;
                var (have, need) = QuestProgress(db, id);
                if (have >= need) { Unlocked.Add(id); opened.Add(id); }
            }
            return opened;
        }

        static int Sat(int a, int b) => (int)Math.Min(MaxScore, (long)Math.Max(0, a) + Math.Max(0, b));

        // ================= 파일 =================

        /// <summary>읽은 파일 다듬기: 이상한 값은 버림. 옛 형식(엽전 · 신내림)은 해금만 남기고 영력은 새로.</summary>
        public static MetaData Clean(MetaData d, GameDatabase db)
        {
            var c = new MetaData();
            if (d == null || d.Game != "mudang") return c;
            if (d.Unlocked != null)
                c.Unlocked = d.Unlocked.Where(id => id != null && db.Characters.ContainsKey(id)).Distinct().ToList();
            if (d.AwardedRuns != null)
                c.AwardedRuns = d.AwardedRuns.Where(r => r != 0).Distinct().Skip(Math.Max(0, d.AwardedRuns.Count - KeepRuns)).ToList();
            c.Normals = Math.Max(0, d.Normals); c.Elites = Math.Max(0, d.Elites); c.GuardianBlocked = Math.Max(0, d.GuardianBlocked);
            if (d.Version == 2 && d.Heroes != null)
                foreach (var h in d.Heroes)
                {
                    if (h == null || h.Id == null || !db.Characters.ContainsKey(h.Id) || c.Heroes.Any(x => x.Id == h.Id)) continue;
                    var nh = new HeroSave
                    {
                        Id = h.Id, Score = Math.Max(0, Math.Min(MaxScore, h.Score)), Levels = db.CleanShin(h.Levels),
                        Cleared = (h.Cleared ?? new List<int>()).Where(x => x >= 1 && x <= 5).Distinct().ToList(),
                    };
                    c.Heroes.Add(nh);
                    // 포인트보다 많이 올린 파일이면 초기화
                    var (p, q) = c.Free(db, nh.Id);
                    if (p < 0 || q < 0) nh.Levels = new ShinLevels();
                }
            return c;
        }
    }
}
