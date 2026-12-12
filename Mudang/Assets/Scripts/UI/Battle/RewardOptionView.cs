using System;
using Mudang.Core.Data;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>보상 하나 (카드 또는 장비). 프리팹(Assets/Prefabs/UI/RewardOptionView)에서 모양을 고친다.</summary>
    public class RewardOptionView : MonoBehaviour
    {
        [SerializeField] Image frame;
        [SerializeField] TMP_Text titleText;
        [SerializeField] TMP_Text kindText;
        [SerializeField] TMP_Text bodyText;
        [SerializeField] Button button;

        [Header("희귀도 · 등급 테두리 색 (일반 · 희귀 · 영웅 · 전설 · 초월)")]
        [SerializeField] Color[] rarityColors =
        {
            new Color(0.92f, 0.92f, 0.92f), new Color(0.35f, 0.8f, 0.4f), new Color(0.65f, 0.4f, 0.9f),
            new Color(0.95f, 0.8f, 0.25f), new Color(0.9f, 0.25f, 0.25f),
        };

        Action onClick;

        void Awake() => button.onClick.AddListener(() => onClick?.Invoke());

        public void Bind(RewardOption o, Action click)
        {
            onClick = click;
            if (o.Card != null)
            {
                var c = o.Card;
                titleText.text = $"{c.Name}  ({c.Cost})";
                kindText.text = Texts.T("rewardoption.01", CardView.TypeName(c.Type), CardView.TargetName(c.Target), Korean.Name(c.Rarity));
                bodyText.text = CardView.FillNumbers(c);
                frame.color = rarityColors[Mathf.Clamp((int)c.Rarity, 0, rarityColors.Length - 1)];
            }
            else
            {
                var e = o.Equipment;
                titleText.text = e.Name;
                kindText.text = Texts.T("rewardoption.02", Korean.Name(e.Slot), Korean.Name(e.Grade));
                var s = e.Text;
                if (e.N != null) s = s.Replace("N", e.N.Value.ToString());
                if (e.M != null) s = s.Replace("M", e.M.Value.ToString());
                bodyText.text = s;
                frame.color = rarityColors[Mathf.Clamp((int)e.Grade, 0, rarityColors.Length - 1)];
            }
        }
    }
}
