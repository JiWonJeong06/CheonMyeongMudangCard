using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Core.Run
{
    /// <summary>
    /// 한 판에서 한 일 (영력 점수 · 해금 퀘스트용, 21_재화_영력_해금 2026-12-19).
    /// 판이 끝나면 각 PC가 자기가 조종한 캐릭터 몫만 받는다 (MetaData.ApplyRun).
    /// 점수는 장 배율을 곱해 반올림한 값으로 쌓는다. 「그 장 첫 클리어 +100」은 PC마다 달라서 MetaData에서 더한다.
    /// </summary>
    [Serializable]
    public sealed class RunRecord
    {
        public const int NormalScore = 10, EliteScore = 25, BossScore = 60, GradeSBonus = 10, NoDownBonus = 40, FirstClearBonus = 100;
        static readonly double[] ChapterMult = { 1, 1.5, 2, 2.5, 3 };

        public int Chapter = 1;
        /// <summary>파티 순서대로 캐릭터 아이디 · 영력 점수 · 이번 장에서 한 번이라도 쓰러졌는지.</summary>
        public List<string> Heroes = new List<string>();
        public List<int> Score = new List<int>();
        public List<bool> Downed = new List<bool>();
        /// <summary>이번 장 전투가 모두 S인지.</summary>
        public bool AllS = true;
        public int Normals, Elites;
        /// <summary>수호 캐릭터가 방어도로 막은 피해 합계.</summary>
        public int GuardianBlocked;
        /// <summary>클리어한 장 (0 = 아직).</summary>
        public int ClearedChapter;

        public static int Mult(int chapter, int points) =>
            (int)Math.Round(points * ChapterMult[Math.Max(0, Math.Min(ChapterMult.Length - 1, chapter - 1))], MidpointRounding.AwayFromZero);

        public void Begin(RunState run)
        {
            Heroes = run.Party.Select(m => m.Def.Id).ToList();
            Score = run.Party.Select(_ => 0).ToList();
            Downed = run.Party.Select(_ => false).ToList();
        }

        /// <summary>전투에서 이김: 점수 · 쓰러짐 · 성적 · 막은 피해.</summary>
        public void BattleWon(RunState run, BattleCore battle, NodeType type)
        {
            Fit(run);
            int points = type == NodeType.Boss ? BossScore : type == NodeType.Elite ? EliteScore : NormalScore;
            if (battle.Grade == "S") points += GradeSBonus;
            else AllS = false;
            if (type == NodeType.Elite) Elites++;
            else if (type != NodeType.Boss) Normals++;
            GuardianBlocked += battle.GuardianBlocked;
            for (int i = 0; i < Heroes.Count; i++)
            {
                Score[i] += Mult(Chapter, points);
                if (battle.EverDowned.Contains(Heroes[i])) Downed[i] = true;
            }
        }

        /// <summary>장 클리어: 한 번도 안 쓰러진 캐릭터 +40.</summary>
        public void ChapterCleared(RunState run)
        {
            Fit(run);
            ClearedChapter = Chapter;
            for (int i = 0; i < Heroes.Count; i++)
                if (!Downed[i]) Score[i] += Mult(Chapter, NoDownBonus);
        }

        /// <summary>목록 길이를 파티에 맞춤 (읽은 파일을 믿지 않음).</summary>
        public void Fit(RunState run)
        {
            if (Heroes == null || Heroes.Count != run.Party.Count || Score == null || Score.Count != Heroes.Count || Downed == null || Downed.Count != Heroes.Count)
                Begin(run);
            Chapter = Math.Max(1, Math.Min(5, Chapter));
            for (int i = 0; i < Score.Count; i++) Score[i] = Math.Max(0, Score[i]);
            Normals = Math.Max(0, Normals); Elites = Math.Max(0, Elites); GuardianBlocked = Math.Max(0, GuardianBlocked);
            ClearedChapter = Math.Max(0, Math.Min(5, ClearedChapter));
        }

        public RunRecord Copy()
        {
            var c = (RunRecord)MemberwiseClone();
            c.Heroes = Heroes?.ToList() ?? new List<string>();
            c.Score = Score?.ToList() ?? new List<int>();
            c.Downed = Downed?.ToList() ?? new List<bool>();
            return c;
        }
    }
}
