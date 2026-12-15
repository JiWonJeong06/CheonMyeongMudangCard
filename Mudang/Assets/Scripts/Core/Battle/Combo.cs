using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 콤보 (장단, 16번 요약 5 · 2026-12-16 정지원). 카드를 뽑을 때마다 소리(덩 · 덕 · 쿵 · 기덕 · 더러러러)가 무작위로 붙고,
    /// 한 캐릭터가 한 차례 안에서 낸 카드 소리가 콤보(3박)와 맞으면 그 마지막 카드의 피해 · 방어도 · 보호막 · 회복이 1.5배(임시),
    /// 궁극기 게이지 +2. 콤보가 끝나면 소리 줄은 처음부터 다시 센다 (「임시」 겹쳐 세지 않음).
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>소리 뽑기는 규칙 난수(Rng)와 따로: 소리 때문에 적 행동 · 섞기 순서가 바뀌지 않게.</summary>
        Rng soundRng;

        /// <summary>지금 처리 중인 카드의 수치 배율 (%). 콤보면 run_settings 「콤보_배율」.</summary>
        int comboPercent = 100;

        public int ComboPercent => db.Setting("콤보_배율", 150);

        int RollSound()
        {
            if (db.Sounds.Count == 0) return -1;
            if (soundRng == null) soundRng = new Rng(1);
            int roll = soundRng.Next(100), sum = 0;
            for (int i = 0; i < db.Sounds.Count; i++)
            {
                sum += db.Sounds[i].weight;
                if (roll < sum) return i;
            }
            return db.Sounds.Count - 1;
        }

        /// <summary>카드를 낼 때: 소리를 이어 붙이고 콤보가 맞으면 돌려준다 (소리 없는 궁극기 카드는 줄에 끼지 않음).</summary>
        ComboDef PushBeat(AllyUnit a, CardInstance card)
        {
            if (card.Sound < 0) return null;
            a.Beats.Add(card.Sound);
            foreach (var c in db.Combos)
            {
                int n = c.Beats.Length;
                if (a.Beats.Count < n) continue;
                bool ok = true;
                for (int i = 0; i < n && ok; i++) ok = a.Beats[a.Beats.Count - n + i] == c.Beats[i];
                if (!ok) continue;
                a.Beats.Clear();
                return c;
            }
            return null;
        }

        /// <summary>이 콤보가 되려면 다음에 낼 소리 (화면 도움말용): 지금까지 낸 소리 끝과 콤보 앞부분이 맞는 것.</summary>
        public System.Collections.Generic.List<(ComboDef combo, int matched)> ComboProgress(AllyUnit a) =>
            db.Combos.Select(c =>
            {
                for (int m = System.Math.Min(c.Beats.Length - 1, a.Beats.Count); m > 0; m--)
                {
                    bool ok = true;
                    for (int i = 0; i < m && ok; i++) ok = a.Beats[a.Beats.Count - m + i] == c.Beats[i];
                    if (ok) return (c, m);
                }
                return (c, 0);
            }).Where(x => x.Item2 > 0).ToList();

        public string SoundName(int sound) => sound >= 0 && sound < db.Sounds.Count ? db.Sounds[sound].name : "";

        /// <summary>콤보 배율을 적용한 수치 (피해 · 방어도 · 보호막 · 회복).</summary>
        int Scale(int v) => comboPercent == 100 ? v : Percent(v, comboPercent);
    }
}
