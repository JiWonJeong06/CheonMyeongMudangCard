using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI
{
    /// <summary>「~할까요?」 창 (2026-12-16): [예] [아니오]. Esc · 아니오 = 닫기.</summary>
    public class ConfirmDialog : MonoBehaviour
    {
        [SerializeField] TMP_Text messageText;
        [SerializeField] Button yesButton;
        [SerializeField] TMP_Text yesLabel;
        [SerializeField] Button noButton;
        [SerializeField] TMP_Text noLabel;

        Action onYes;

        void Awake()
        {
            yesButton.onClick.AddListener(() => { var a = onYes; Close(); a?.Invoke(); });
            noButton.onClick.AddListener(Close);
        }

        public bool IsOpen => gameObject.activeSelf;

        public void Open(string message, string yes, string no, Action onYes)
        {
            this.onYes = onYes;
            messageText.text = message;
            if (yesLabel != null) yesLabel.text = yes;
            if (noLabel != null) noLabel.text = no;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
        }

        public void Close()
        {
            onYes = null;
            gameObject.SetActive(false);
        }

        void OnEnable() => BackStack.Push(this, Close);
        void OnDisable() => BackStack.Remove(this);
    }
}
