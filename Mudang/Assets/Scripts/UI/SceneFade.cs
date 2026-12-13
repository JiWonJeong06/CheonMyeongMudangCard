using System;
using System.Collections;
using Mudang.Data;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Mudang.UI
{
    /// <summary>
    /// 씬 전환 페이드 + 로딩 화면 (2026-12-14 정지원).
    /// 큰 전환(타이틀 → 지도, 지도 → 전투)은 로딩 화면(일월오봉도 한 장 + 「불러오는 중」 + 도움말)을 2.5초 이상 보여 주고,
    /// 나머지(전투 → 지도, 타이틀로)는 검게 어두워졌다 밝아지기만.
    /// 멀티 손님은 방장이 씬을 바꾸므로 NGO 씬 사건을 보고 같은 화면을 띄운다.
    /// 화면은 Resources/UI/SceneFade 프리팹.
    /// </summary>
    public class SceneFade : MonoBehaviour
    {
        [SerializeField] CanvasGroup group;          // 전체 (검은 막)
        [SerializeField] CanvasGroup loadingPanel;   // 로딩 화면
        [SerializeField] TMP_Text loadingText;
        [SerializeField] TMP_Text tipText;
        [SerializeField] float fadeOutSeconds = 0.3f;
        [SerializeField] float fadeInSeconds = 0.4f;
        [Tooltip("로딩 화면을 적어도 이만큼 보여 줌 (초)")]
        [SerializeField] float loadingSeconds = 2.5f;
        [Tooltip("ui_texts의 loading.tip.1 ~ N")]
        [SerializeField] int tipCount = 6;

        static SceneFade instance;
        bool busy;
        string target;
        NetworkSceneManager watched;

        /// <summary>전환 중 (전투 시작 글자 · 연출은 이게 끝난 뒤에).</summary>
        public static bool Busy => instance != null && instance.busy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() => Get();

        static SceneFade Get()
        {
            if (instance != null) return instance;
            var prefab = Resources.Load<SceneFade>("UI/SceneFade");
            if (prefab == null) return null;
            instance = Instantiate(prefab);
            instance.name = "SceneFade";
            DontDestroyOnLoad(instance.gameObject);
            instance.group.alpha = 0f;
            instance.group.blocksRaycasts = false;
            instance.loadingPanel.alpha = 0f;
            return instance;
        }

        /// <summary>로딩 화면이 필요한 전환인지: 타이틀 → 지도, 무엇이든 → 전투.</summary>
        public static bool NeedsLoading(string from, string to) => to == "Battle" || (to == "Map" && from == "Title");

        /// <summary>어두워진 뒤 load를 부르고, 씬 scene이 열리면 밝아짐.</summary>
        public static void Go(string scene, Action load)
        {
            var f = Get();
            if (f == null) { load?.Invoke(); return; }
            bool loading = NeedsLoading(SceneManager.GetActiveScene().name, scene);
            if (f.busy) { f.target = scene; load?.Invoke(); return; } // 전환 중 또 바뀜: 막은 그대로, 기다릴 씬만 바꿈
            f.StartCoroutine(f.Run(scene, loading, load));
        }

        void Update()
        {
            // 멀티 손님: 방장이 씬을 바꾸기 시작하면 같은 전환 화면
            var nm = NetworkManager.Singleton;
            var sm = nm != null ? nm.SceneManager : null;
            if (sm == watched) return;
            if (watched != null) watched.OnSceneEvent -= OnSceneEvent;
            watched = sm;
            if (watched != null) watched.OnSceneEvent += OnSceneEvent;
        }

        void OnSceneEvent(SceneEvent e)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || e.SceneEventType != SceneEventType.Load || e.ClientId != nm.LocalClientId) return;
            Go(e.SceneName, null);
        }

        IEnumerator Run(string scene, bool loading, Action load)
        {
            busy = true;
            target = scene;
            group.blocksRaycasts = true;
            yield return FadeTo(group, 1f, fadeOutSeconds);

            float shownAt = Time.unscaledTime;
            if (loading)
            {
                loadingText.text = Texts.T("loading.01");
                tipText.text = tipCount > 0 ? Texts.T("loading.tip." + UnityEngine.Random.Range(1, tipCount + 1)) : "";
                yield return FadeTo(loadingPanel, 1f, 0.2f);
            }

            bool loaded = false;
            void OnLoaded(Scene s, LoadSceneMode m) { if (s.name == target) loaded = true; }
            SceneManager.sceneLoaded += OnLoaded;
            load?.Invoke();
            if (SceneManager.GetActiveScene().name == target) loaded = true; // 손님: 사건보다 먼저 열렸을 때
            float giveUp = Time.unscaledTime + 30f;
            while (!loaded && Time.unscaledTime < giveUp) yield return null;
            SceneManager.sceneLoaded -= OnLoaded;

            if (loading)
            {
                while (Time.unscaledTime - shownAt < loadingSeconds) yield return null;
                yield return FadeTo(loadingPanel, 0f, 0.2f);
            }
            yield return null; // 새 씬이 한 번 그려진 뒤에 밝아짐
            yield return FadeTo(group, 0f, fadeInSeconds);
            group.blocksRaycasts = false;
            busy = false;
        }

        static IEnumerator FadeTo(CanvasGroup g, float to, float seconds)
        {
            float from = g.alpha;
            for (float t = 0; t < seconds; t += Time.unscaledDeltaTime)
            {
                g.alpha = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            g.alpha = to;
        }
    }
}
