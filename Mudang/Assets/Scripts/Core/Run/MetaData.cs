using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Run
{
    /// <summary>
    /// 판 밖 진행 (이 PC에만): 엽전 · 해금한 캐릭터. 판이 끝나면 엽전을 받고, 명부에서 캐릭터를 해금한다.
    /// 기본 캐릭터(박규혁 · 하영 · 한주원)는 처음부터 열림, 나머지는 엽전으로 (2026-12-14 정지원).
    /// 파일은 믿지 않고 고쳐 읽는다 (음수 · 없는 아이디는 버림).
    /// </summary>
    [Serializable]
    public sealed class MetaData
    {
        public const int MaxCoins = 9999999;
        const int KeepRuns = 30;

        public int Version = 1;
        public string Game = "mudang";
        public int Coins;
        public List<string> Unlocked = new List<string>();
        /// <summary>엽전을 이미 받은 판 번호 (같은 판을 두 번 받지 않게).</summary>
        public List<int> AwardedRuns = new List<int>();
        /// <summary>신내림 단계 (캐릭터마다). 올리는 방법 · 엽전 가격은 아직 정하지 않음.</summary>
        public List<ShinSave> Shin = new List<ShinSave>();

        [Serializable]
        public sealed class ShinSave
        {
            public string Id;
            public ShinLevels Levels = new ShinLevels();
        }

        /// <summary>신내림 한 단계 올리기 (해금한 캐릭터만, 엽전). 성공하면 null, 아니면 이유.</summary>
        public string BuyShin(GameDatabase db, string id, string key)
        {
            if (!IsUnlocked(db, id)) return L.T("해금한 캐릭터만 올릴 수 있음");
            var cur = ShinOf(id);
            int lv = cur.Get(key);
            var price = db.ShinPrice(key, lv);
            if (price == null) return L.T("더 올릴 수 없음");
            if (Coins < price.Value) return L.F("엽전이 모자람 (필요 {0}, 있음 {1})", price.Value, Coins);
            Coins -= price.Value;
            cur.Set(key, lv + 1);
            var save = Shin.FirstOrDefault(s => s.Id == id);
            if (save == null) Shin.Add(save = new ShinSave { Id = id });
            save.Levels = cur;
            return null;
        }

        /// <summary>그 캐릭터의 신내림 단계 (없으면 모두 0).</summary>
        public ShinLevels ShinOf(string id) => Shin.FirstOrDefault(s => s.Id == id)?.Levels?.Copy() ?? new ShinLevels();

        public static HeroInfo Info(GameDatabase db, string id) => db.HeroInfos.FirstOrDefault(c => c.Id == id);

        public bool IsUnlocked(GameDatabase db, string id)
        {
            var info = Info(db, id);
            return info != null && !info.Upcoming && db.Characters.ContainsKey(id) && (info.Default || Unlocked.Contains(id));
        }

        /// <summary>판이 끝난 뒤 엽전 받기. 받았으면 true (이미 받은 판이면 false).</summary>
        public bool Award(int runId, int coins)
        {
            if (runId == 0 || AwardedRuns.Contains(runId)) return false;
            AwardedRuns.Add(runId);
            while (AwardedRuns.Count > KeepRuns) AwardedRuns.RemoveAt(0);
            Coins = (int)Math.Min(MaxCoins, (long)Coins + Math.Max(0, coins));
            return true;
        }

        /// <summary>캐릭터 해금. 성공하면 null, 아니면 이유.</summary>
        public string Unlock(GameDatabase db, string id)
        {
            var info = Info(db, id);
            if (info == null) return L.T("없는 캐릭터");
            if (info.Upcoming) return L.T("아직 준비 중인 캐릭터");
            if (IsUnlocked(db, id)) return L.T("이미 해금함");
            if (Coins < info.Price) return L.F("엽전이 모자람 (필요 {0}, 있음 {1})", info.Price, Coins);
            Coins -= info.Price;
            Unlocked.Add(id);
            return null;
        }

        /// <summary>읽은 파일 다듬기: 이상한 값은 버림.</summary>
        public static MetaData Clean(MetaData d, GameDatabase db)
        {
            var c = new MetaData();
            if (d == null || d.Game != "mudang") return c;
            c.Coins = Math.Max(0, Math.Min(MaxCoins, d.Coins));
            if (d.Unlocked != null)
                c.Unlocked = d.Unlocked.Where(id => id != null && db.Characters.ContainsKey(id)).Distinct().ToList();
            if (d.AwardedRuns != null)
                c.AwardedRuns = d.AwardedRuns.Where(r => r != 0).Distinct().Skip(Math.Max(0, d.AwardedRuns.Count - KeepRuns)).ToList();
            if (d.Shin != null)
                foreach (var s in d.Shin)
                    if (s != null && s.Id != null && db.Characters.ContainsKey(s.Id) && c.Shin.All(x => x.Id != s.Id))
                        c.Shin.Add(new ShinSave { Id = s.Id, Levels = db.CleanShin(s.Levels) });
            return c;
        }
    }
}
