using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mudang.UI
{
    /// <summary>
    /// 상점 주인 (2026-12-16 정지원): 카드 = 부적 파는 할머니, 장비 = 보부상 아저씨.
    /// 상점과 전투 보상 화면 오른쪽에 크게 서 있고, 말풍선으로 인사한다.
    /// 이스터에그: 주인을 누르면 대사가 바뀐다 (각 5개, ui_texts의 shop.talk_card.1~5 · shop.talk_equip.1~5).
    /// </summary>
    public class ShopKeeperView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] Image keeper;
        [SerializeField] Sprite cardKeeper;
        [SerializeField] Sprite equipKeeper;
        [SerializeField] TMP_Text bubbleText;
        [SerializeField] int talkCount = 5;

        bool cards;
        int lastTalk = -1;
        Coroutine pop;

        void Awake()
        {
            // 그림의 투명한 곳은 누르기에서 뺌 (주인 몸을 눌렀을 때만)
            keeper.raycastTarget = true;
            keeper.alphaHitTestMinimumThreshold = 0.2f;
        }

        void OnEnable() => lastTalk = -1;   // 상점 · 보상 화면이 새로 열리면 인사부터

        /// <summary>cards: 카드 쪽(할머니)이면 true, 장비 쪽(아저씨)이면 false.</summary>
        public void Show(bool cards)
        {
            if (this.cards != cards || lastTalk < 0) SetText(Texts.T(cards ? "shop.greet_card" : "shop.greet_equip"));
            this.cards = cards;
            keeper.sprite = cards ? cardKeeper : equipKeeper;
            keeper.preserveAspect = true;
        }

        public void OnPointerClick(PointerEventData e)
        {
            // 바로 전과 다른 대사
            int n = Mathf.Max(1, talkCount);
            int k = Random.Range(0, n);
            if (n > 1 && k == lastTalk) k = (k + 1 + Random.Range(0, n - 1)) % n;
            lastTalk = k;
            SetText(Texts.T((cards ? "shop.talk_card." : "shop.talk_equip.") + (k + 1)));
            if (pop != null) StopCoroutine(pop);
            pop = StartCoroutine(Pop());
        }

        void SetText(string s) { if (bubbleText != null) bubbleText.text = s; }

        /// <summary>말풍선과 주인이 톡 튀어 오름.</summary>
        IEnumerator Pop()
        {
            var bubble = bubbleText != null ? bubbleText.transform.parent : null;
            var body = keeper.transform;
            for (float t = 0; t < 0.18f; t += Time.unscaledDeltaTime)
            {
                float s = 1f + 0.08f * Mathf.Sin(t / 0.18f * Mathf.PI);
                if (bubble != null) bubble.localScale = Vector3.one * s;
                body.localScale = new Vector3(1f, 1f + 0.02f * Mathf.Sin(t / 0.18f * Mathf.PI), 1f);
                yield return null;
            }
            if (bubble != null) bubble.localScale = Vector3.one;
            body.localScale = Vector3.one;
            pop = null;
        }
    }
}
