using Mudang.Core.Run;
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

        public const string MapScene = "Map";
        public const string BattleScene = "Battle";

        public static void GoToMap() => SceneManager.LoadScene(MapScene);
        public static void GoToBattle() => SceneManager.LoadScene(BattleScene);
    }
}
