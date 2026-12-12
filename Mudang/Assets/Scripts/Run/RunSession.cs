using System.Collections.Generic;
using Mudang.Core.Run;
using Mudang.Data;
using UnityEngine.SceneManagement;

namespace Mudang.Run
{
    /// <summary>
    /// 씬이 바뀌어도 이어지는 지금 판. 지도 씬이 만들고, 전투 씬이 읽는다.
    /// (멀티에서는 방장만 들고 있고 손님에게는 보여 줄 것만 보낸다 — 8단계)
    /// </summary>
    public static class RunSession
    {
        public static RunState Current;

        public const string TitleScene = "Title";
        public const string MapScene = "Map";
        public const string BattleScene = "Battle";

        /// <summary>새 판 (자리 1 · 2 · 3 순서의 캐릭터 = 진형). 저장한 판은 지움.</summary>
        public static void StartNew(IList<string> partyInSlotOrder)
        {
            RunSaveStore.Delete();
            Current = new RunState(GameData.Db, partyInSlotOrder, UnityEngine.Random.Range(1, int.MaxValue));
            GoToMap();
        }

        /// <summary>저장한 판 이어 하기. 못 읽으면 이유.</summary>
        public static string Continue()
        {
            var run = RunSaveStore.Load(GameData.Db, out var error);
            if (run == null) return error ?? "저장한 판이 없어요";
            Current = run;
            GoToMap();
            return null;
        }

        public static void GoToTitle() => SceneManager.LoadScene(TitleScene);
        public static void GoToMap() => SceneManager.LoadScene(MapScene);
        public static void GoToBattle() => SceneManager.LoadScene(BattleScene);
    }
}
