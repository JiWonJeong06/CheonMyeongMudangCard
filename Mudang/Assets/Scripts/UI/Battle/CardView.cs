using System;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>손패 카드 한 장. 프리팹(Assets/Prefabs/UI/CardView)에서 모양을 고친다.</summary>
    public class CardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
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
        [Header("손패에서 움직이는 빠르기")]
        [SerializeField] float follow = 16f;

        public CardInstance Card { get; private set; }
        Action<CardView> onClick;
        RectTransform inner;
        RectTransform rt;

        // 손패 자리 (BattleScreen이 부채꼴로 정해 줌)
        Vector2 poseTarget;
        float rotTarget, scaleTarget = 1f;
        bool posed, held;
        Action<CardView, bool> onHover;
        Action<CardView, PointerEventData> onBeginDrag, onDrag, onEndDrag;

        void Awake()
        {
            button.onClick.AddListener(() => onClick?.Invoke(this));
            inner = frame.rectTransform;
            rt = (RectTransform)transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        public void SetHandlers(Action<CardView, bool> hover, Action<CardView, PointerEventData> begin,
                                Action<CardView, PointerEventData> drag, Action<CardView, PointerEventData> end)
        {
            onHover = hover; onBeginDrag = begin; onDrag = drag; onEndDrag = end;
        }

        public void SetPose(Vector2 pos, float rotation, float scale)
        {
            poseTarget = pos; rotTarget = rotation; scaleTarget = scale;
            if (!posed) { posed = true; rt.anchoredPosition = pos; rt.localEulerAngles = new Vector3(0, 0, rotation); }
        }

        void Update()
        {
            if (held || !posed) return;
            float k = 1f - Mathf.Exp(-follow * Time.unscaledDeltaTime);
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, poseTarget, k);
            float z = Mathf.LerpAngle(rt.localEulerAngles.z, rotTarget, k);
            rt.localEulerAngles = new Vector3(0, 0, z);
            rt.localScale = Vector3.Lerp(rt.localScale, Vector3.one * scaleTarget, k);
        }

        // ---- 잡기: 손에 든 카드는 마우스를 따라감. 놓으면 BattleScreen이 발동 여부를 정함 ----
        public void BeginHold()
        {
            held = true;
            group.blocksRaycasts = false; // 밑의 대상이 마우스를 받게
            rt.localEulerAngles = Vector3.zero;
            transform.SetAsLastSibling();
        }

        public void Hold(Vector2 localPos, float scale, bool ready)
        {
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, localPos, 0.6f);
            rt.localScale = Vector3.Lerp(rt.localScale, Vector3.one * scale, 0.35f);
            frame.color = ready ? Color.Lerp(baseColor, Color.white, 0.6f) : baseColor;
        }

        public void EndHold()
        {
            held = false;
            group.blocksRaycasts = true;
            frame.color = baseColor;
        }

        public void OnPointerEnter(PointerEventData e) => onHover?.Invoke(this, true);
        public void OnPointerExit(PointerEventData e) => onHover?.Invoke(this, false);
        public void OnBeginDrag(PointerEventData e) => onBeginDrag?.Invoke(this, e);
        public void OnDrag(PointerEventData e) => onDrag?.Invoke(this, e);
        public void OnEndDrag(PointerEventData e) => onEndDrag?.Invoke(this, e);

        Color baseColor = Color.white;

        public void Bind(CardInstance card, int currentCost, bool affordable, bool selected, Action<CardView> click)
        {
            Card = card;
            onClick = click;
            var d = card.Def;
            baseColor = rarityColors[Mathf.Clamp((int)d.Rarity, 0, rarityColors.Length - 1)];
            if (!held) frame.color = baseColor;
            costText.text = currentCost.ToString();
            nameText.text = d.Name;
            typeText.text = (d.IsUltimate ? Texts.T("card.ult") : TypeName(d.Type)) + $" · {TargetName(d.Target)}" + (d.Exhaust ? Texts.T("card.01") : "");
            bodyText.text = FillNumbers(d);
            SetSound(card.Sound);
            group.alpha = affordable ? 1f : unaffordableAlpha;
            inner.anchoredPosition = new Vector2(0, selected ? selectedLift : 0);
        }

        TMP_Text soundText; // 장단 소리 글자 (부적 가운데 도장처럼). 이름 글자를 본떠 실행 중에 만듦

        /// <summary>장단 소리 (2026-12-16 정지원 A안: 부적 위에 한글 글자). -1이면 숨김.</summary>
        void SetSound(int sound)
        {
            var sounds = Mudang.Data.GameData.Db.Sounds;
            bool on = sound >= 0 && sound < sounds.Count;
            if (soundText == null)
            {
                if (!on) return;
                soundText = Instantiate(nameText, nameText.transform.parent, false);
                soundText.name = "Sound";
                var rt = soundText.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = soundAt;
                rt.sizeDelta = new Vector2(150, 56);
                soundText.alignment = TextAlignmentOptions.Center;
                soundText.enableAutoSizing = true; soundText.fontSizeMin = 14; soundText.fontSizeMax = 40;
                soundText.color = soundColor;
                soundText.fontStyle = FontStyles.Bold;
                soundText.raycastTarget = false;
            }
            soundText.gameObject.SetActive(on);
            if (on) soundText.text = sounds[sound].name;
        }

        [Header("장단 소리 글자")]
        [SerializeField] Vector2 soundAt = new Vector2(0, 48);
        [SerializeField] Color soundColor = new Color(0.92f, 0.22f, 0.16f, 0.92f); // 부적 인주 빛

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
            CardTarget.AllAlliesExceptSelf => Texts.T("card.13"), CardTarget.StrongestAlly => Texts.T("card.15"),
            CardTarget.StrongestEnemy => Texts.T("card.16"), _ => Texts.T("card.14"),
        };
    }
}
