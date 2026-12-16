#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.InputSystem;

namespace Mudang.Run
{
    /// <summary>
    /// 개발자 키 (2026-12-16 정지원, Unity 편집기 Play에서만 · 빌드에는 안 들어감):
    /// F1 = 엽전 +1000, F2 = 엽전 -1000 (0 아래로는 안 내려감),
    /// F12 = 게임 데이터 초기화 (엽전 · 해금 · 신내림 · 저장한 판). 실수 막기: 1초 안에 두 번 눌러야 함.
    /// 편집기와 빌드는 같은 저장 폴더를 써서, 초기화하면 빌드한 게임의 기록도 지워짐.
    /// </summary>
    public class DevKeys : MonoBehaviour
    {
        const int CoinStep = 1000;
        const float ResetWindow = 1f;   // 초기화: 두 번째 누름까지 시간
        const float ToastTime = 2f;

        float resetArmedUntil = -1f;
        string toast;
        float toastUntil;
        GUIStyle style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject("[DevKeys]");
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<DevKeys>();
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.f1Key.wasPressedThisFrame)
            {
                MetaStore.DevAddCoins(CoinStep);
                Show($"[개발자] 엽전 +{CoinStep} → {MetaStore.Coins}");
            }
            if (k.f2Key.wasPressedThisFrame)
            {
                MetaStore.DevAddCoins(-CoinStep);
                Show($"[개발자] 엽전 -{CoinStep} → {MetaStore.Coins}");
            }
            if (k.f12Key.wasPressedThisFrame)
            {
                if (Time.unscaledTime <= resetArmedUntil)
                {
                    resetArmedUntil = -1f;
                    MetaStore.DevReset();
                    Show("[개발자] 게임 데이터 초기화 (엽전 · 해금 · 신내림 · 저장한 판)");
                }
                else
                {
                    resetArmedUntil = Time.unscaledTime + ResetWindow;
                    Show("[개발자] 초기화하려면 F12를 한 번 더 누르세요");
                }
            }
        }

        void Show(string text)
        {
            toast = text;
            toastUntil = Time.unscaledTime + ToastTime;
            Debug.Log(text);
        }

        void OnGUI()
        {
            if (toast == null || Time.unscaledTime > toastUntil) return;
            style ??= new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width / 2f - 330, 20, 660, 48), toast, style);
        }
    }
}
#endif
