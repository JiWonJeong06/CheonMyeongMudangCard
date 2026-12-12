using UnityEngine;

namespace Mudang.Run
{
    /// <summary>설정 (소리 · 화면). 이 PC의 PlayerPrefs에 저장하고 게임을 켤 때 적용.</summary>
    public static class GameSettings
    {
        public static readonly Vector2Int[] Resolutions = { new Vector2Int(1920, 1080), new Vector2Int(1600, 900), new Vector2Int(1280, 720) };

        const string VolumeKey = "settings.volume", FullscreenKey = "settings.fullscreen", ResolutionKey = "settings.resolution";

        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); AudioListener.volume = Volume; }
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, 1) == 1;
            set { PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0); ApplyScreen(); }
        }

        public static int ResolutionIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(ResolutionKey, 0), 0, Resolutions.Length - 1);
            set { PlayerPrefs.SetInt(ResolutionKey, Mathf.Clamp(value, 0, Resolutions.Length - 1)); ApplyScreen(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyAtStart()
        {
            AudioListener.volume = Volume;
            ApplyScreen();
        }

        static void ApplyScreen()
        {
#if !UNITY_EDITOR
            var r = Resolutions[ResolutionIndex];
            Screen.SetResolution(r.x, r.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
#endif
            PlayerPrefs.Save();
        }
    }
}
