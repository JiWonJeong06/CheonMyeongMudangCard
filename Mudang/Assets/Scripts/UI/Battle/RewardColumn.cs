using System;
using System.Collections.Generic;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>보상 화면에서 캐릭터 한 명 줄: 이름 + 보상 3개 + 건너뛰기.</summary>
    public class RewardColumn : MonoBehaviour
    {
        [SerializeField] TMP_Text nameText;
        [SerializeField] RectTransform optionsArea;
        [SerializeField] Button skipButton;
        [SerializeField] TMP_Text doneText;
        [SerializeField] CanvasGroup group;

        readonly List<RewardOptionView> views = new List<RewardOptionView>();
        Action onSkip;

        void Awake() => skipButton.onClick.AddListener(() => onSkip?.Invoke());

        public void Build(string characterName, List<RewardOption> options, RewardOptionView prefab, Action<int> onPick, Action skip)
        {
            nameText.text = characterName;
            onSkip = skip;
            foreach (var v in views) Destroy(v.gameObject);
            views.Clear();
            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var v = Instantiate(prefab, optionsArea);
                v.Bind(options[i], () => onPick(idx));
                views.Add(v);
            }
        }

        /// <summary>done: 골랐음. mine: 내가 고를 캐릭터 (아니면 다른 사람이 고르는 중).</summary>
        public void SetState(bool done, bool mine, string ownerName)
        {
            group.interactable = !done && mine;
            group.alpha = done || !mine ? 0.4f : 1f;
            doneText.gameObject.SetActive(done || !mine);
            doneText.text = done ? Texts.T("rewardcolumn.01") : Texts.T("rewardcolumn.02", ownerName);
        }
    }
}
