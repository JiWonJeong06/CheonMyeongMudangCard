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
    /// 타이틀 씬: 타이틀(게임 시작 · 이어 하기 · 도감 · 설정 · 종료) → 시작 방식(혼자 하기 · 방 만들기 · 코드로 참가) → 대기실 · 캐릭터 선택.
    /// Steam 친구 초대는 Steamworks를 붙일 때 (지금은 초대 코드만).
    /// </summary>
    public class TitleScreen : MonoBehaviour
    {
        [Header("타이틀")]
        [SerializeField] GameObject titlePanel;
        [SerializeField] Button startButton;
        [SerializeField] Button continueButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button codexButton;
        [SerializeField] Button quitButton;
        [SerializeField] TMP_Text versionText;

        [Header("시작 방식")]
        [SerializeField] GameObject modePanel;
        [SerializeField] Button soloButton;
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

        bool waitingForRoom;

        void Start()
        {
            startButton.onClick.AddListener(() => Show(modePanel));
            continueButton.onClick.AddListener(() => { var e = RunSession.Continue(); if (e != null) { versionText.text = e; Refresh(); } });
            settingsButton.onClick.AddListener(() => settingsScreen.Open());
            if (codexButton != null) codexButton.onClick.AddListener(() => { titlePanel.SetActive(false); codexScreen.Open(() => Show(titlePanel)); });
            quitButton.onClick.AddListener(Quit);

            soloButton.onClick.AddListener(() => OpenLobby(new LocalLobby(new LobbyState(GameData.Db.Characters.Keys.ToList())), () => Show(modePanel)));
            hostButton.onClick.AddListener(() => { waitingForRoom = true; _ = SessionManager.Instance.HostAsync(); });
            joinButton.onClick.AddListener(() => { waitingForRoom = true; _ = SessionManager.Instance.JoinAsync(codeInput.text); });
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
            Show(titlePanel);
        }

        void OnDestroy()
        {
            if (SessionManager.Instance != null) SessionManager.Instance.Changed -= Refresh;
        }

        void Update()
        {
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
            titlePanel.SetActive(panel == titlePanel);
            modePanel.SetActive(panel == modePanel);
            Refresh();
        }

        void Refresh()
        {
            continueButton.gameObject.SetActive(RunSaveStore.Exists);
            var sm = SessionManager.Instance;
            bool busy = sm != null && (sm.IsBusy || sm.InSession);
            hostButton.interactable = joinButton.interactable = soloButton.interactable = !busy;
            if (sm != null && modePanel.activeSelf)
            {
                string last = sm.Messages.Count > 0 ? sm.Messages[sm.Messages.Count - 1] : "";
                modeMessage.text = sm.IsBusy ? Texts.T("title.02") : last;
                if (RunSaveStore.Exists && string.IsNullOrEmpty(modeMessage.text))
                    modeMessage.text = Texts.T("title.03");
            }
            if (waitingForRoom && sm != null && !sm.IsBusy && !sm.InSession) waitingForRoom = false; // 실패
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
