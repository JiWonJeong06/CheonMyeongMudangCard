using Mudang.Run;
using Mudang.UI.Title;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI
{
    /// <summary>
    /// 일시정지 (2026-12-16 정지원): 왼쪽 위 [Ⅱ] 버튼 또는 Esc → [계속하기] [다시하기] [설정] [나가기].
    /// - 다시하기: 이 전투를 처음부터 (전투 씬 · 혼자 할 때만, 저장한 판 = 전투 고르기 직전에서 같은 칸을 다시 고름)
    /// - 나가기: 타이틀로 (판은 저장되어 「이어 하기」. 전투 중이면 그 전투 전부터). 멀티면 방에서 나감
    /// 혼자 할 때는 열려 있는 동안 시간을 멈춤 (연출 멈춤). 멀티는 멈추지 않음.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] Button pauseButton;
        [SerializeField] GameObject panel;
        [SerializeField] TMP_Text titleText;
        [SerializeField] Button continueButton;
        [SerializeField] Button retryButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button exitButton;
        [SerializeField] TMP_Text continueLabel, retryLabel, settingsLabel, exitLabel;
        [SerializeField] SettingsScreen settings;
        [SerializeField] ConfirmDialog confirm;

        public bool IsOpen => panel.activeSelf;

        void Awake()
        {
            pauseButton.onClick.AddListener(() => { if (IsOpen) Close(); else Open(); });
            continueButton.onClick.AddListener(Close);
            settingsButton.onClick.AddListener(() => settings.Open());
            retryButton.onClick.AddListener(() => confirm.Open(Texts.T("pause.retry_ask"), Texts.T("pause.yes"), Texts.T("pause.no"), Retry));
            exitButton.onClick.AddListener(() => confirm.Open(Texts.T(RunSession.IsMulti ? "pause.exit_ask_multi" : "pause.exit_ask"),
                Texts.T("pause.yes"), Texts.T("pause.no"), Exit));
            panel.SetActive(false);
            settings.gameObject.SetActive(false);
            confirm.gameObject.SetActive(false);
        }

        void OnDestroy() { if (IsOpen) Time.timeScale = 1f; }

        public void Open()
        {
            if (SceneFade.Busy) return;
            panel.SetActive(true);
            transform.SetAsLastSibling();
            BackStack.Push(this, Close);
            if (!RunSession.IsMulti) Time.timeScale = 0f;
            Refresh();
        }

        public void Close()
        {
            panel.SetActive(false);
            settings.gameObject.SetActive(false);
            confirm.Close();
            BackStack.Remove(this);
            Time.timeScale = 1f;
        }

        void Refresh()
        {
            titleText.text = Texts.T("pause.title");
            continueLabel.text = Texts.T("pause.continue");
            retryLabel.text = Texts.T("pause.retry");
            settingsLabel.text = Texts.T("pause.settings");
            exitLabel.text = Texts.T("pause.exit");
            retryButton.gameObject.SetActive(RunSession.CanRetryBattle);
        }

        void Retry()
        {
            Close();
            var e = RunSession.RetryBattle();
            if (e != null) Debug.LogWarning("[다시하기] " + e);
        }

        void Exit()
        {
            Close();
            RunSession.LeaveToTitle();
        }
    }
}
