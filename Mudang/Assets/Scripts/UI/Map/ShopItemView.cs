using System;
using Mudang.Core.Data;
using Mudang.Core.Run;
using Mudang.UI.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>상점 물건 하나. 카드는 「사기」 버튼 1개, 장비는 누구에게 줄지 캐릭터 버튼 3개.</summary>
    public class ShopItemView : MonoBehaviour
    {
        [SerializeField] Image frame;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text kindText;
        [SerializeField] TMP_Text bodyText;
        [SerializeField] TMP_Text priceText;
        [SerializeField] Button[] buyButtons = new Button[3];
        [SerializeField] TMP_Text[] buyLabels = new TMP_Text[3];
        [SerializeField] GameObject soldMark;

        [Header("희귀도 · 등급 테두리 색 (일반 · 희귀 · 영웅 · 전설 · 초월)")]
        [SerializeField] Color[] rarityColors =
        {
            new Color(0.92f, 0.92f, 0.92f), new Color(0.35f, 0.8f, 0.4f), new Color(0.65f, 0.4f, 0.9f),
            new Color(0.95f, 0.8f, 0.25f), new Color(0.9f, 0.25f, 0.25f),
        };

        readonly Action[] actions = new Action[3];

        void Awake()
        {
            for (int i = 0; i < buyButtons.Length; i++)
            {
                int k = i;
                buyButtons[i].onClick.AddListener(() => actions[k]?.Invoke());
            }
        }

        /// <summary>buyers: (버튼 글, 누르면 할 일). 카드면 1개, 장비면 파티 인원만큼.</summary>
        public void Bind(RunState run, ShopItem item, string currency, params (string label, Action act)[] buyers)
        {
            if (item.Card != null)
            {
                var c = item.Card;
                titleText.text = $"{c.Name}  ({c.Cost})";
                kindText.text = $"{run.Party[item.MemberIndex].Def.Name} · {CardView.TypeName(c.Type)} · {CardView.TargetName(c.Target)} · {Korean.Name(c.Rarity)}";
                bodyText.text = CardView.FillNumbers(c);
                frame.color = rarityColors[Mathf.Clamp((int)c.Rarity, 0, rarityColors.Length - 1)];
            }
            else
            {
                var e = item.Equipment;
                titleText.text = e.Name;
                kindText.text = $"{Korean.Name(e.Slot)} · {Korean.Name(e.Grade)}";
                var s = e.Text;
                if (e.N != null) s = s.Replace("N", e.N.Value.ToString());
                if (e.M != null) s = s.Replace("M", e.M.Value.ToString());
                bodyText.text = s;
                frame.color = rarityColors[Mathf.Clamp((int)e.Grade, 0, rarityColors.Length - 1)];
            }
            priceText.text = $"{currency} {item.Price}";
            soldMark.SetActive(item.Sold);
            for (int i = 0; i < buyButtons.Length; i++)
            {
                bool on = !item.Sold && i < buyers.Length;
                buyButtons[i].gameObject.SetActive(on);
                actions[i] = on ? buyers[i].act : null;
                if (on) buyLabels[i].text = buyers[i].label;
            }
        }
    }
}
