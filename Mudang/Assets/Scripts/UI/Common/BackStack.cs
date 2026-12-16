using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Mudang.UI
{
    /// <summary>
    /// Esc = 뒤로 (2026-12-16 정지원). 화면 · 창이 열릴 때 Push, 닫힐 때 Remove → Esc는 맨 마지막에 연 것의 「뒤로」를 부름.
    /// 씬의 기본 화면(타이틀 · 지도 · 전투)도 처음에 Push: 타이틀은 「게임을 끌까요?」, 지도 · 전투는 일시정지.
    /// 글 입력칸에 쓰는 중이거나 키 바꾸기 중(Blocked)이면 쓰지 않음.
    /// </summary>
    public static class BackStack
    {
        static readonly List<(UnityEngine.Object owner, Action back)> list = new List<(UnityEngine.Object, Action)>();

        /// <summary>설정에서 키를 바꾸는 중 (Esc는 그 화면이 씀).</summary>
        public static bool Blocked;

        public static void Push(UnityEngine.Object owner, Action back)
        {
            Remove(owner);
            list.Add((owner, back));
        }

        public static void Remove(UnityEngine.Object owner) => list.RemoveAll(x => x.owner == owner || x.owner == null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            list.Clear();
            Blocked = false;
            var go = new GameObject("[BackStack]");
            go.hideFlags = HideFlags.HideInHierarchy;
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Runner>();
            // 씬이 바뀌면 일시정지를 풂 (일시정지 창에서 나가기 · 다시하기)
            SceneManager.sceneLoaded += (s, m) => Time.timeScale = 1f;
        }

        static bool Typing()
        {
            var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            var input = sel != null ? sel.GetComponent<TMP_InputField>() : null;
            return input != null && input.isFocused;
        }

        class Runner : MonoBehaviour
        {
            void Update()
            {
                var kb = Keyboard.current;
                if (kb == null || !kb.escapeKey.wasPressedThisFrame || Blocked || Typing() || SceneFade.Busy) return;
                list.RemoveAll(x => x.owner == null);
                if (list.Count == 0) return;
                list[list.Count - 1].back?.Invoke();
            }
        }
    }
}
