using System;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>손패 카드 한 장. 프리팹(Assets/Prefabs/UI/CardView)에서 모양을 고친다.</summary>
    public class CardView : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] Image frame;
        [SerializeField] TMP_Text costText;
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text typeText;
        [SerializeField] TMP_Text bodyText;
        [SerializeField] Button button;
        [SerializeField] CanvasGroup group;

        [Header("희귀도 테두리 색 (일반 · 희귀 · 영웅 · 전설 · 초월)")]
        [SerializeField] Color[] rarityColors =
        {
            new Color(0.92f, 0.92f, 0.92f), new Color(0.35f, 0.8f, 0.4f), new Color(0.65f, 0.4f, 0.9f),
            new Color(0.95f, 0.8f, 0.25f), new Color(0.9f, 0.25f, 0.25f),
        };

        [Header("낼 수 없을 때 투명도")]
        [SerializeField, Range(0, 1)] float unaffordableAlpha = 0.45f;
        [Header("고른 카드가 위로 올라오는 높이")]
        [SerializeField] float selectedLift = 30f;

        public CardInstance Card { get; private set; }
        Action<CardView> onClick;
        RectTransform inner;

        void Awake()
        {
            button.onClick.AddListener(() => onClick?.Invoke(this));
            inner = frame.rectTransform;
        }

        public void Bind(CardInstance card, int currentCost, bool affordable, bool selected, Action<CardView> click)
        {
            Card = card;
            onClick = click;
            var d = card.Def;
            frame.color = rarityColors[Mathf.Clamp((int)d.Rarity, 0, rarityColors.Length - 1)];
            costText.text = currentCost.ToString();
            nameText.text = d.Name;
            typeText.text = $"{TypeName(d.Type)} · {TargetName(d.Target)}" + (d.Exhaust ? Texts.T("card.01") : "");
            bodyText.text = FillNumbers(d);
            group.alpha = affordable ? 1f : unaffordableAlpha;
            inner.anchoredPosition = new Vector2(0, selected ? selectedLift : 0);
        }

        /// <summary>효과문의 N · M 자리에 실제 숫자를 넣는다.</summary>
        public static string FillNumbers(CardDef d)
        {
            var s = d.Text;
            if (d.N != null) s = s.Replace("N", d.N.Value.ToString());
            if (d.M != null) s = s.Replace("M", d.M.Value.ToString());
            return s;
        }

        public static string TypeName(CardType t) => t switch
        {
            CardType.Attack => Texts.T("card.02"), CardType.Skill => Texts.T("card.03"), _ => Texts.T("card.04"),
        };

        public static string TargetName(CardTarget t) => t switch
        {
            CardTarget.Front => Texts.T("card.05"), CardTarget.Back => Texts.T("card.06"), CardTarget.Chosen => Texts.T("card.07"),
            CardTarget.Random => Texts.T("card.08"), CardTarget.AllEnemies => Texts.T("card.09"), CardTarget.Self => Texts.T("card.10"),
            CardTarget.ChosenAlly => Texts.T("card.11"), CardTarget.AllAllies => Texts.T("card.12"),
            CardTarget.AllAlliesExceptSelf => Texts.T("card.13"), _ => Texts.T("card.14"),
        };
    }
}
