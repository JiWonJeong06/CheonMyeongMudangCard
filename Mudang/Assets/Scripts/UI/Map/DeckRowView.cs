using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>덱 · 장비 목록의 한 줄: 이름 · 설명 + 버튼 최대 3개 (팔기 · 강화 A · 강화 B).</summary>
    public class DeckRowView : MonoBehaviour
    {
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text detailText;
        [SerializeField] Button[] buttons = new Button[3];
        [SerializeField] TMP_Text[] buttonLabels = new TMP_Text[3];

        readonly Action[] actions = new Action[3];

        void Awake()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                int k = i;
                buttons[i].onClick.AddListener(() => actions[k]?.Invoke());
            }
        }

        public void Set(string name, string detail, params (string label, Action act)[] acts)
        {
            nameText.text = name;
            detailText.text = detail;
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i < acts.Length && acts[i].act != null;
                buttons[i].gameObject.SetActive(on);
                actions[i] = on ? acts[i].act : null;
                if (on) buttonLabels[i].text = acts[i].label;
            }
        }
    }
}
