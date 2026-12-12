using System;
using System.Collections.Generic;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 씨앗값(seed)으로 만드는 무작위. 같은 씨앗 + 같은 명령 = 같은 결과라서
    /// 테스트를 되풀이할 수 있고, 멀티에서 방장이 결과를 정하기도 쉽다.
    /// </summary>
    public sealed class Rng
    {
        readonly Random random;

        public Rng(int seed) { random = new Random(seed); }

        /// <summary>0 이상 max 미만.</summary>
        public int Next(int max) => random.Next(max);

        public T Pick<T>(IReadOnlyList<T> list) => list[random.Next(list.Count)];

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
