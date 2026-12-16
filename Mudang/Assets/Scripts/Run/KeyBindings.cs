using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mudang.Run
{
    /// <summary>전투 단축키 (2026-12-16 정지원). 설정 → 조작에서 바꿈. Esc는 고정 (뒤로 · 일시정지).</summary>
    public enum GameKey
    {
        Card1, Card2, Card3, Card4, Card5, Card6, Card7, Card8, Card9, Card10, Card11, Card12,
        TargetLeft, TargetRight, Confirm, EndTurn, ComboHelp,
    }

    /// <summary>
    /// 키 배치 (이 PC의 PlayerPrefs). 기본: 1~0 · - · = 카드 1~12번째 / ← → 대상 / Space 내기 / E 차례 끝 / Tab 장단 도움말.
    /// 이미 다른 일에 쓰는 키를 고르면 두 키를 서로 바꿈. Enter는 언제나 「내기」로도 씀.
    /// </summary>
    public static class KeyBindings
    {
        public static readonly Key[] Defaults =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6,
            Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0, Key.Minus, Key.Equals,
            Key.LeftArrow, Key.RightArrow, Key.Space, Key.E, Key.Tab,
        };

        public static int Count => Defaults.Length;

        public static event Action Changed;

        static string PrefKey(GameKey k) => "keys." + k;

        public static Key Get(GameKey k)
        {
            int v = PlayerPrefs.GetInt(PrefKey(k), (int)Defaults[(int)k]);
            return Enum.IsDefined(typeof(Key), v) && Usable((Key)v) ? (Key)v : Defaults[(int)k];
        }

        /// <summary>쓸 수 없는 키: 없음 · Esc · 윈도우 키 · Enter(언제나 내기).</summary>
        public static bool Usable(Key key) =>
            key != Key.None && key != Key.Escape && key != Key.LeftMeta && key != Key.RightMeta
            && key != Key.Enter && key != Key.NumpadEnter && key != Key.IMESelected;

        /// <summary>키를 바꿈. 같은 키를 쓰던 일이 있으면 그 일에 이 일의 원래 키를 줌.</summary>
        public static void Set(GameKey k, Key key)
        {
            if (!Usable(key)) return;
            var old = Get(k);
            for (int i = 0; i < Count; i++)
            {
                var other = (GameKey)i;
                if (other != k && Get(other) == key) PlayerPrefs.SetInt(PrefKey(other), (int)old);
            }
            PlayerPrefs.SetInt(PrefKey(k), (int)key);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static void ResetAll()
        {
            for (int i = 0; i < Count; i++) PlayerPrefs.DeleteKey(PrefKey((GameKey)i));
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static bool Pressed(GameKey k)
        {
            var kb = Keyboard.current;
            return kb != null && kb[Get(k)].wasPressedThisFrame;
        }

        /// <summary>「내기」: 정한 키 또는 Enter.</summary>
        public static bool ConfirmPressed()
        {
            var kb = Keyboard.current;
            return kb != null && (Pressed(GameKey.Confirm) || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
        }

        /// <summary>화면에 보일 키 이름 (키보드 배열에 맞춤).</summary>
        public static string KeyName(Key key)
        {
            switch (key)
            {
                case Key.LeftArrow: return "←";
                case Key.RightArrow: return "→";
                case Key.UpArrow: return "↑";
                case Key.DownArrow: return "↓";
                case Key.Space: return "Space";
            }
            var kb = Keyboard.current;
            string name = kb != null && key != Key.None ? kb[key].displayName : key.ToString();
            return string.IsNullOrEmpty(name) ? key.ToString() : name.Length == 1 ? name.ToUpperInvariant() : name;
        }
    }
}
