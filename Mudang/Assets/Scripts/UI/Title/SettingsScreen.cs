using System;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 설정 (2026-12-16 정지원): 위 탭 5개 [그래픽 · 사운드 · 게임플레이 · 기타 · 조작]. 바꾸는 즉시 저장.
    /// 조작: 키 칸을 누르고 새 키를 누르면 바뀜 (Esc = 취소, 이미 쓰는 키면 서로 바꿈).
    /// 줄마다 왼쪽 이름 · 오른쪽 [◀ 값 ▶] 또는 막대. 글은 ui_texts.csv (settings.*).
    /// </summary>
    public class SettingsScreen : MonoBehaviour
    {
        [Serializable]
        public class Choice
        {
            public Button prev, next;
            public TMP_Text value;
        }

        [Serializable]
        public class KeyRow
        {
            public TMP_Text label;
            public Button button;
            public TMP_Text value;
        }

        [Serializable]
        public class Bar
        {
            public Slider slider;
            public TMP_Text value;
        }

        [SerializeField] TMP_Text headerText;
        [SerializeField] Button[] tabButtons = new Button[4];
        [SerializeField] TMP_Text[] tabLabels = new TMP_Text[4];
        [SerializeField] GameObject[] pages = new GameObject[4];
        [SerializeField] Color tabOn = new Color(0.85f, 0.65f, 0.3f);
        [SerializeField] Color tabOff = new Color(0.25f, 0.24f, 0.3f);

        [Header("줄 이름 (글 키와 같은 순서)")]
        [SerializeField] TMP_Text[] rowLabels;
        [SerializeField] string[] rowKeys;

        [Header("그래픽")]
        [SerializeField] Choice screenMode;
        [SerializeField] Choice resolution;
        [SerializeField] Choice vsync;
        [SerializeField] Choice maxFps;
        [SerializeField] Choice shake;
        [SerializeField] TMP_Text graphicsNote;

        [Header("사운드")]
        [SerializeField] Bar master;
        [SerializeField] Bar music;
        [SerializeField] Bar sfx;
        [SerializeField] Choice mute;
        [SerializeField] TMP_Text soundNote;

        [Header("게임플레이")]
        [SerializeField] Choice comboHelp;
        [SerializeField] Choice numbers;
        [SerializeField] TMP_Text keysText;

        [Header("기타")]
        [SerializeField] Choice language;
        [SerializeField] TMP_Text versionText;
        [SerializeField] Button resetButton;
        [SerializeField] TMP_Text resetLabel;

        [Header("조작 (GameKey 순서)")]
        [SerializeField] KeyRow[] keyRows;
        [SerializeField] Button keysResetButton;
        [SerializeField] TMP_Text keysResetLabel;
        [SerializeField] TMP_Text keysNote;

        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text closeLabel;

        const float ResetWindow = 2f;   // 설정 초기화: 두 번째 누름까지
        int page;
        int capturing = -1;   // 새 키를 기다리는 줄
        float resetArmedUntil = -1f;

        void Awake()
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int p = i;
                if (tabButtons[i] != null) tabButtons[i].onClick.AddListener(() => { page = p; Refresh(); });
            }

            Flip(screenMode, () => GameSettings.Fullscreen = !GameSettings.Fullscreen);
            Step(resolution, d => GameSettings.ResolutionIndex -= d);   // ◀ = 더 큰 해상도 (목록 앞쪽)
            Flip(vsync, () => GameSettings.VSync = !GameSettings.VSync);
            Step(maxFps, d => GameSettings.FrameRateIndex += d);
            Flip(shake, () => GameSettings.ScreenShake = !GameSettings.ScreenShake);

            Slide(master, v => GameSettings.Volume = v);
            Slide(music, v => GameSettings.MusicVolume = v);
            Slide(sfx, v => GameSettings.SfxVolume = v);
            Flip(mute, () => GameSettings.Mute = !GameSettings.Mute);

            Flip(comboHelp, () => GameSettings.ComboHelpAtStart = !GameSettings.ComboHelpAtStart);
            Flip(numbers, () => GameSettings.DamageNumbers = !GameSettings.DamageNumbers);

            if (language != null)   // 언어 (2026-12-16 정지원: 한국어 · English · 日本語) → 바꾸면 화면을 새로 그림
            {
                language.prev.onClick.AddListener(() => Texts.SetLanguage((Texts.Language + 2) % 3));
                language.next.onClick.AddListener(() => Texts.SetLanguage((Texts.Language + 1) % 3));
            }
            if (resetButton != null) resetButton.onClick.AddListener(OnReset);
            if (keyRows != null)
                for (int i = 0; i < keyRows.Length; i++)
                {
                    int k = i;
                    if (keyRows[i]?.button != null) keyRows[i].button.onClick.AddListener(() => { capturing = capturing == k ? -1 : k; Refresh(); });
                }
            if (keysResetButton != null) keysResetButton.onClick.AddListener(() => { capturing = -1; KeyBindings.ResetAll(); Refresh(); });
            if (closeButton != null) closeButton.onClick.AddListener(Close);
        }

        public void Close() => gameObject.SetActive(false);

        void OnEnable() => Mudang.UI.BackStack.Push(this, Close);

        void OnDisable()
        {
            Mudang.UI.BackStack.Remove(this);
            capturing = -1;
            Mudang.UI.BackStack.Blocked = false;
        }

        void Flip(Choice c, Action act)
        {
            if (c == null) return;
            c.prev.onClick.AddListener(() => { act(); Refresh(); });
            c.next.onClick.AddListener(() => { act(); Refresh(); });
        }

        void Step(Choice c, Action<int> act)
        {
            if (c == null) return;
            c.prev.onClick.AddListener(() => { act(-1); Refresh(); });
            c.next.onClick.AddListener(() => { act(+1); Refresh(); });
        }

        void Slide(Bar b, Action<float> act)
        {
            if (b == null) return;
            b.slider.minValue = 0; b.slider.maxValue = 1;
            b.slider.onValueChanged.AddListener(v => { act(v); Refresh(); });
        }

        void OnReset()
        {
            if (Time.unscaledTime <= resetArmedUntil)
            {
                resetArmedUntil = -1f;
                GameSettings.ResetAll();
            }
            else resetArmedUntil = Time.unscaledTime + ResetWindow;
            Refresh();
        }

        public void Open()
        {
            gameObject.SetActive(true);
            resetArmedUntil = -1f;
            Refresh();
        }

        void Update()
        {
            // 초기화 확인 글이 시간이 지나면 원래대로
            if (resetArmedUntil > 0 && Time.unscaledTime > resetArmedUntil) { resetArmedUntil = -1f; Refresh(); }

            // 키 바꾸기: 다음에 누른 키 (Esc = 취소)
            Mudang.UI.BackStack.Blocked = capturing >= 0;
            var kb = Keyboard.current;
            if (capturing < 0 || kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) { capturing = -1; Refresh(); return; }
            foreach (var key in kb.allKeys)
            {
                if (key == null || !key.wasPressedThisFrame || !KeyBindings.Usable(key.keyCode)) continue;
                KeyBindings.Set((GameKey)capturing, key.keyCode);
                capturing = -1;
                Refresh();
                return;
            }
        }

        static string OnOff(bool on) => Texts.T(on ? "settings.on" : "settings.off");

        void Refresh()
        {
            if (headerText != null) headerText.text = Texts.T("settings.title");
            for (int i = 0; i < tabButtons.Length; i++)
            {
                if (tabButtons[i] != null) tabButtons[i].image.color = i == page ? tabOn : tabOff;
                if (tabLabels[i] != null) tabLabels[i].text = Texts.T("settings.tab." + i);
                if (pages[i] != null) pages[i].SetActive(i == page);
            }
            if (rowLabels != null)
                for (int i = 0; i < rowLabels.Length && i < rowKeys.Length; i++)
                    if (rowLabels[i] != null) rowLabels[i].text = Texts.T(rowKeys[i]);

            // 그래픽
            Set(screenMode, Texts.T(GameSettings.Fullscreen ? "settings.fullscreen" : "settings.windowed"));
            var r = GameSettings.Resolutions[GameSettings.ResolutionIndex];
            Set(resolution, $"{r.x} × {r.y}");
            Set(vsync, OnOff(GameSettings.VSync));
            int fps = GameSettings.FrameRates[GameSettings.FrameRateIndex];
            Set(maxFps, fps == 0 ? Texts.T("settings.fps_none") : fps.ToString());
            if (maxFps != null)
            {
                bool on = !GameSettings.VSync;   // 수직 동기화를 켜면 모니터에 맞춰서 최대 프레임은 안 씀
                maxFps.prev.interactable = maxFps.next.interactable = on;
                maxFps.value.alpha = on ? 1f : 0.4f;
            }
            Set(shake, OnOff(GameSettings.ScreenShake));
            if (graphicsNote != null) graphicsNote.text = Texts.T("settings.graphics_note");

            // 사운드
            SetBar(master, GameSettings.Volume);
            SetBar(music, GameSettings.MusicVolume);
            SetBar(sfx, GameSettings.SfxVolume);
            Set(mute, OnOff(GameSettings.Mute));
            if (soundNote != null) soundNote.text = Texts.T("settings.sound_note");

            // 게임플레이
            Set(comboHelp, OnOff(GameSettings.ComboHelpAtStart));
            Set(numbers, OnOff(GameSettings.DamageNumbers));
            if (keysText != null) keysText.text = Texts.T("settings.keys_soon");

            // 조작
            if (keyRows != null)
                for (int i = 0; i < keyRows.Length && i < KeyBindings.Count; i++)
                {
                    var kr = keyRows[i];
                    if (kr == null) continue;
                    if (kr.label != null) kr.label.text = Texts.T("keys.row." + (GameKey)i);
                    if (kr.value != null) kr.value.text = i == capturing ? Texts.T("keys.press") : KeyBindings.KeyName(KeyBindings.Get((GameKey)i));
                    if (kr.button != null) kr.button.image.color = i == capturing ? tabOn : tabOff;
                }
            if (keysResetLabel != null) keysResetLabel.text = Texts.T("keys.reset");
            if (keysNote != null) keysNote.text = Texts.T("keys.note");

            // 기타
            Set(language, Texts.LanguageNames[Texts.Language]);
            if (versionText != null) versionText.text = Application.version;
            if (resetLabel != null) resetLabel.text = Texts.T(resetArmedUntil > 0 ? "settings.reset_confirm" : "settings.reset");
            if (closeLabel != null) closeLabel.text = Texts.T("settings.close");
        }

        static void Set(Choice c, string text) { if (c != null && c.value != null) c.value.text = text; }

        static void SetBar(Bar b, float v)
        {
            if (b == null) return;
            b.slider.SetValueWithoutNotify(v);
            if (b.value != null) b.value.text = Mathf.RoundToInt(v * 100) + "%";
        }
    }
}
