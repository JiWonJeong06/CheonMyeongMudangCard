using System.Linq;
using Mudang.Core.Net;
using Mudang.Data;
using Mudang.Network;
using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 타이틀 씬: 타이틀(게임 시작 · 설정 · 종료) → 시작 방식 [싱글플레이: 새로 하기 · 이어 하기] [멀티플레이: 닉네임 · 방 만들기 · 코드로 참가]
    /// + 아래 [뒤로] [명부] (2026-12-16 정지원 배치) → 대기실 · 캐릭터 선택.
    /// 방을 만들거나 들어가는 동안은 시작 방식 화면의 버튼 · 입력칸을 모두 막음 (연결 중에 다른 걸 누르면 꼬임).
    /// Steam 친구 초대는 Steamworks를 붙일 때 (지금은 초대 코드만).
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        [Header("타이틀")]
        [SerializeField] GameObject titlePanel;
        [SerializeField] Button startButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button quitButton;
        [SerializeField] TMP_Text versionText;

        [Header("시작 방식")]
        [SerializeField] GameObject modePanel;
        [SerializeField] Button soloButton;         // 새로 하기
        [SerializeField] Button continueButton;     // 이어 하기 (저장한 판이 없으면 흐림)
        [SerializeField] Button codexButton;
        [SerializeField] Button hostButton;
        [SerializeField] TMP_InputField codeInput;
        [Tooltip("멀티에서 다른 사람에게 보이는 닉네임 (이 PC에 저장)")]
        [SerializeField] TMP_InputField nicknameInput;
        [SerializeField] Button joinButton;
        [SerializeField] Button modeBackButton;
        [SerializeField] TMP_Text modeMessage;

        [Header("다른 화면")]
        [SerializeField] LobbyScreen lobbyScreen;
        [SerializeField] SettingsScreen settingsScreen;
        [SerializeField] CodexScreen codexScreen;
        [SerializeField] LobbySync lobbySync;
        [Tooltip("「게임을 종료할까요?」 창 (Esc · 종료 버튼)")]
        [SerializeField] ConfirmDialog quitDialog;

        bool waitingForRoom;
        const float NewRunConfirmTime = 3f;   // 저장한 판이 있을 때 [새로 하기]를 한 번 더 눌러야 하는 시간
        float newRunArmedUntil = -1f;
        TMP_Text soloLabel;

        void Start()
        {
            startButton.onClick.AddListener(() => Show(modePanel));
            continueButton.onClick.AddListener(() => { var e = RunSession.Continue(); if (e != null) { modeMessage.text = e; Refresh(); } });
            settingsButton.onClick.AddListener(() => settingsScreen.Open());
            if (codexButton != null) codexButton.onClick.AddListener(() => { modePanel.SetActive(false); codexScreen.Open(() => Show(modePanel)); });
            quitButton.onClick.AddListener(AskQuit);

            soloLabel = soloButton.GetComponentInChildren<TMP_Text>(true);
            soloButton.onClick.AddListener(OnNewRun);
            hostButton.onClick.AddListener(() => { if (Busy) return; waitingForRoom = true; _ = SessionManager.Instance.HostAsync(); Refresh(); });
            joinButton.onClick.AddListener(() => { if (Busy) return; waitingForRoom = true; _ = SessionManager.Instance.JoinAsync(codeInput.text); Refresh(); });
            modeBackButton.onClick.AddListener(() => Show(titlePanel));
            codeInput.characterLimit = 12;
            codeInput.contentType = TMP_InputField.ContentType.Alphanumeric;
            if (nicknameInput != null)
            {
                nicknameInput.contentType = TMP_InputField.ContentType.Standard;
                nicknameInput.lineType = TMP_InputField.LineType.SingleLine;
                nicknameInput.characterLimit = LobbyState.MaxNameLength;
                nicknameInput.text = Nickname.Current;
                if (nicknameInput.placeholder is TMP_Text ph) ph.text = Texts.T("title.nickname_hint");
                nicknameInput.onValueChanged.AddListener(Nickname.Save);
                nicknameInput.onEndEdit.AddListener(_ => nicknameInput.SetTextWithoutNotify(Nickname.Current));
            }

            if (SessionManager.Instance != null) SessionManager.Instance.Changed += Refresh;
            versionText.text = Texts.T("title.01", Application.version);
            if (!string.IsNullOrEmpty(RunSession.TitleMessage)) { versionText.text = RunSession.TitleMessage; RunSession.TitleMessage = null; }
            settingsScreen.gameObject.SetActive(false);
            lobbyScreen.gameObject.SetActive(false);
            if (codexScreen != null) codexScreen.gameObject.SetActive(false);
            if (quitDialog != null) quitDialog.gameObject.SetActive(false);
            Show(titlePanel);
            BackStack.Push(this, OnEscape);   // 설정 · 확인 창은 열릴 때 따로 위에 쌓임
        }

        /// <summary>Esc (2026-12-16 정지원): 명부 · 대기실 → 앞 화면, 시작 방식 → 타이틀, 타이틀 → 「게임을 종료할까요?」.</summary>
        void OnEscape()
        {
            if (codexScreen != null && codexScreen.gameObject.activeSelf) { codexScreen.Back(); return; }
            if (lobbyScreen.gameObject.activeSelf) { lobbyScreen.Back(); return; }
            if (modePanel.activeSelf) { if (modeBackButton.interactable) Show(titlePanel); return; }
            AskQuit();
        }

        void AskQuit()
        {
            if (quitDialog == null) { Quit(); return; }
            quitDialog.Open(Texts.T("title.quit_ask"), Texts.T("pause.yes"), Texts.T("pause.no"), Quit);
        }

        void OnDestroy()
        {
            if (SessionManager.Instance != null) SessionManager.Instance.Changed -= Refresh;
        }

        /// <summary>방을 만들거나 들어가는 중 (이때는 모든 버튼을 막음).</summary>
        bool Busy
        {
            get
            {
                var sm = SessionManager.Instance;
                return waitingForRoom || (sm != null && (sm.IsBusy || sm.InSession));
            }
        }

        /// <summary>[새로 하기]: 저장한 판이 있으면 한 번 더 눌러야 시작 (저장한 판은 새 판을 시작할 때 덮어씀).</summary>
        void OnNewRun()
        {
            if (Busy) return;
            if (RunSaveStore.Exists && Time.unscaledTime > newRunArmedUntil)
            {
                newRunArmedUntil = Time.unscaledTime + NewRunConfirmTime;
                Refresh();
                return;
            }
            newRunArmedUntil = -1f;
            OpenLobby(new LocalLobby(new LobbyState(GameData.Db.Characters.Keys.ToList())), () => Show(modePanel));
        }

        void Update()
        {
            if (newRunArmedUntil > 0 && Time.unscaledTime > newRunArmedUntil) { newRunArmedUntil = -1f; Refresh(); }
            // 방에 들어가 대기실 상태를 받으면 대기실로
            if (waitingForRoom && lobbySync != null && lobbySync.IsSpawned)
            {
                waitingForRoom = false;
                OpenLobby(lobbySync, LeaveRoom);
            }
            // 멀티 대기실인데 방이 끊김 (방장이 나감 · 거절)
            if (openLobby is LobbySync && !lobbySync.IsSpawned)
            {
                openLobby = null;
                Show(modePanel);
            }
        }

        ILobby openLobby;

        void OpenLobby(ILobby lobby, System.Action back)
        {
            openLobby = lobby;
            titlePanel.SetActive(false);
            modePanel.SetActive(false);
            lobbyScreen.Open(lobby, back);
        }

        async void LeaveRoom()
        {
            openLobby = null;
            Show(modePanel);
            if (SessionManager.Instance != null) await SessionManager.Instance.LeaveAsync();
        }

        void Show(GameObject panel)
        {
            if (panel != null) { openLobby = null; lobbyScreen.Close(); }
            newRunArmedUntil = -1f;
            titlePanel.SetActive(panel == titlePanel);
            modePanel.SetActive(panel == modePanel);
            Refresh();
        }

        void Refresh()
        {
            var sm = SessionManager.Instance;
            if (waitingForRoom && sm != null && !sm.IsBusy && !sm.InSession) waitingForRoom = false; // 실패
            bool busy = Busy;
            // 방을 만들거나 들어가는 동안은 시작 방식 화면을 모두 막음
            soloButton.interactable = hostButton.interactable = joinButton.interactable = modeBackButton.interactable = !busy;
            continueButton.interactable = !busy && RunSaveStore.Exists;
            if (codexButton != null) codexButton.interactable = !busy;
            codeInput.interactable = !busy;
            if (nicknameInput != null) nicknameInput.interactable = !busy;

            bool armed = newRunArmedUntil > 0;
            if (soloLabel != null) soloLabel.text = Texts.T(armed ? "title.new_confirm" : "scene_title.08");
            if (modePanel.activeSelf)
            {
                string last = sm != null && sm.Messages.Count > 0 ? sm.Messages[sm.Messages.Count - 1] : "";
                modeMessage.text = busy ? Texts.T("title.02") : armed ? Texts.T("title.new_warn") : last;
                if (RunSaveStore.Exists && string.IsNullOrEmpty(modeMessage.text))
                    modeMessage.text = Texts.T("title.03");
            }
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
