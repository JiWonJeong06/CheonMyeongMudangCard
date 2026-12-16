using UnityEngine;

namespace Mudang.Run
{
    /// <summary>
    /// 설정 (2026-12-16 정지원: 그래픽 · 사운드 · 게임플레이 · 기타 4묶음). 이 PC의 PlayerPrefs에 저장하고 게임을 켤 때 적용.
    /// 배경음악 · 효과음 크기는 값만 저장 (소리 파일이 아직 없음 → 소리를 넣을 때 MusicVolume · SfxVolume을 곱해 씀).
    /// </summary>
    public static class GameSettings
    {
        public static readonly Vector2Int[] Resolutions = { new Vector2Int(1920, 1080), new Vector2Int(1600, 900), new Vector2Int(1280, 720) };
        /// <summary>최대 프레임 고르기 (0 = 제한 없음). 수직 동기화를 켜면 모니터에 맞춤.</summary>
        public static readonly int[] FrameRates = { 30, 60, 120, 0 };

        const string VolumeKey = "settings.volume", FullscreenKey = "settings.fullscreen", ResolutionKey = "settings.resolution";
        const string VSyncKey = "settings.vsync", FpsKey = "settings.fps", ShakeKey = "settings.shake";
        const string MusicKey = "settings.music", SfxKey = "settings.sfx", MuteKey = "settings.mute";
        const string ComboHelpKey = "settings.combo_help", NumbersKey = "settings.numbers";
        const string LanguageKey = "settings.language";

        public static event System.Action Changed;

        // ---------- 그래픽 ----------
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

        public static bool VSync
        {
            get => PlayerPrefs.GetInt(VSyncKey, 1) == 1;
            set { PlayerPrefs.SetInt(VSyncKey, value ? 1 : 0); ApplyFrame(); }
        }

        public static int FrameRateIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, 1), 0, FrameRates.Length - 1);
            set { PlayerPrefs.SetInt(FpsKey, Mathf.Clamp(value, 0, FrameRates.Length - 1)); ApplyFrame(); }
        }

        /// <summary>세게 맞을 때 화면 흔들림 · 타격 멈춤.</summary>
        public static bool ScreenShake
        {
            get => PlayerPrefs.GetInt(ShakeKey, 1) == 1;
            set => SetInt(ShakeKey, value ? 1 : 0);
        }

        // ---------- 사운드 ----------
        /// <summary>전체 소리 크기.</summary>
        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 0.8f));
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); ApplySound(); }
        }

        public static float MusicVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 0.8f));
            set { PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value)); ApplySound(); }
        }

        public static float SfxVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(SfxKey, 0.8f));
            set { PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value)); ApplySound(); }
        }

        public static bool Mute
        {
            get => PlayerPrefs.GetInt(MuteKey, 0) == 1;
            set { PlayerPrefs.SetInt(MuteKey, value ? 1 : 0); ApplySound(); }
        }

        // ---------- 게임플레이 ----------
        /// <summary>전투를 시작할 때 장단 도움말 창을 켜 둠.</summary>
        public static bool ComboHelpAtStart
        {
            get => PlayerPrefs.GetInt(ComboHelpKey, 0) == 1;
            set => SetInt(ComboHelpKey, value ? 1 : 0);
        }

        /// <summary>피해 · 회복 · 막음 숫자를 띄움.</summary>
        public static bool DamageNumbers
        {
            get => PlayerPrefs.GetInt(NumbersKey, 1) == 1;
            set => SetInt(NumbersKey, value ? 1 : 0);
        }

        // ---------- 기타 ----------
        /// <summary>설정만 처음 값으로 (엽전 · 해금 · 신내림 · 저장한 판은 그대로).</summary>
        // ---------- 기타 ----------
        /// <summary>언어 (2026-12-16 정지원): 0 한국어 · 1 English · 2 日本語. 설정 초기화해도 그대로 둠.</summary>
        public static int Language
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(LanguageKey, 0), 0, 2);
            set => SetInt(LanguageKey, Mathf.Clamp(value, 0, 2));
        }

        public static void ResetAll()
        {
            foreach (var k in new[] { VolumeKey, FullscreenKey, ResolutionKey, VSyncKey, FpsKey, ShakeKey, MusicKey, SfxKey, MuteKey, ComboHelpKey, NumbersKey })
                PlayerPrefs.DeleteKey(k);
            ApplySound(); ApplyFrame(); ApplyScreen();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyAtStart()
        {
            ApplySound();
            ApplyFrame();
            ApplyScreen();
        }

        static void SetInt(string key, int v) { PlayerPrefs.SetInt(key, v); PlayerPrefs.Save(); Changed?.Invoke(); }

        static void ApplySound()
        {
            AudioListener.volume = Mute ? 0f : Volume;
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        static void ApplyFrame()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            int fps = FrameRates[FrameRateIndex];
            Application.targetFrameRate = VSync || fps == 0 ? -1 : fps;
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        static void ApplyScreen()
        {
#if !UNITY_EDITOR
            var r = Resolutions[ResolutionIndex];
            Screen.SetResolution(r.x, r.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
#endif
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
