using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI
{
    /// <summary>
    /// 상점 주인 (2026-12-16 정지원): 카드 = 부적 파는 할머니, 장비 = 보부상 아저씨.
    /// 상점과 전투 보상 화면 오른쪽에 크게 서 있고, 말풍선으로 인사한다.
    /// </summary>
    public class ShopKeeperView : MonoBehaviour
    {
        [SerializeField] Image keeper;
        [SerializeField] Sprite cardKeeper;
        [SerializeField] Sprite equipKeeper;
        [SerializeField] TMP_Text bubbleText;

        /// <summary>cards: 카드 쪽(할머니)이면 true, 장비 쪽(아저씨)이면 false.</summary>
        public void Show(bool cards)
        {
            keeper.sprite = cards ? cardKeeper : equipKeeper;
            keeper.preserveAspect = true;
            if (bubbleText != null) bubbleText.text = Texts.T(cards ? "shop.greet_card" : "shop.greet_equip");
        }
    }
}
