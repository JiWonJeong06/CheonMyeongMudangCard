using System;
using System.Linq;
using Mudang.Core.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 아군 · 적 한 명. 프리팹(Assets/Prefabs/UI/UnitView)에서 모양을 고친다.
    /// 몸(body)에는 Resources/Dot/아이디 도트가 들어가고, 없으면 색 네모 + 이름으로 보인다.
    /// </summary>
    public class UnitView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Header("연결")]
        [SerializeField] Image body;
        [SerializeField] TMP_Text nameText;
        [SerializeField] Image hpFill;
        [SerializeField] TMP_Text hpText;
        [Tooltip("상태 아이콘. 순서: 방어도 · 보호막 · 공격력 · 주술력 · 반격 · 버팀 · 지킴 (그림은 Art/UI/StatusIcons)")]
        [SerializeField] GameObject[] statusIcons;
        [SerializeField] TMP_Text[] statusValues;  // 아이콘마다 숫자 (버팀 · 지킴은 비움)
        [SerializeField] GameObject statusTip;     // 아이콘에 마우스를 올리면 뜨는 설명 창
        [SerializeField] TMP_Text statusTipText;
        [SerializeField] TMP_Text infoText;        // 적: 앞줄 · 뒷줄 등 (아군은 비움)
        [Tooltip("아군 에너지 네모 칸 (최대 에너지만큼 보임). 적은 숨김")]
        [SerializeField] GameObject energyRoot;
        [SerializeField] Image[] energyCells;
        [SerializeField] GameObject intentRoot;    // 적의 뒤집힌 카드
        [SerializeField] TMP_Text intentText;
        [SerializeField] GameObject turnMarker;    // 지금 차례 표시
        [SerializeField] Image targetGlow;         // 고를 수 있는 대상 표시
        [SerializeField] Button button;

        [Header("아군 모습 (2026-12-14: 적 쪽을 보게 좌우 뒤집기, 1.5배)")]
        [SerializeField] float allyBodyScale = 1.5f;
        [SerializeField] bool allyBodyFlip = true;
        [SerializeField] Vector2 allyBodyOffset = new Vector2(0, 30); // 커진 만큼 이름과 안 겹치게 위로

        [Header("에너지 칸 색 (2026-12-14 정지원)")]
        [SerializeField] Color energyEmpty = new Color(0.35f, 0.35f, 0.38f);   // 빈 칸: 회색
        [SerializeField] Color energyNow = new Color(0.3f, 0.8f, 0.35f);       // 지금 에너지: 초록
        [SerializeField] Color energyNext = new Color(0.95f, 0.8f, 0.2f);      // 다음 차례에 더 받는 몫: 노랑

        [Header("색")]
        [SerializeField] Color allyColor = new Color(0.3f, 0.5f, 0.8f);
        [SerializeField] Color enemyColor = new Color(0.7f, 0.3f, 0.3f);
        [SerializeField] Color downedColor = new Color(0.25f, 0.25f, 0.25f);

        [Header("적 카드의 대상 힌트를 보여 줄지 (보안: 손님에게는 대상 힌트만 보냄)")]
        [SerializeField] bool showIntentTarget = true;

        public Unit Unit { get; private set; }
        Action<UnitView> onClick;
        Action<UnitView, bool> onHover; // 멀티: 노리는 대상을 동료에게 보여 주기
        Sprite defaultSprite;
        Vector2 bodyBasePos;
        static readonly string[] StatusKeys = { "block", "shield", "attack", "spell", "counter", "undying", "cover" };
        readonly string[] statusTips = new string[StatusKeys.Length];
        int shownTip = -1;
        Sprite[] idleFrames;   // 아이들 모션 (Resources/DotIdle/아이디/00, 01, …). 없으면 첫 장면만
        float idleFps, idleTime;

        void Awake()
        {
            defaultSprite = body.sprite;
            if (statusTip != null) statusTip.SetActive(false);
            bodyBasePos = body.rectTransform.anchoredPosition;
            button.onClick.AddListener(() => onClick?.Invoke(this));
        }

        public void Bind(Unit unit, Action<UnitView> click, Action<UnitView, bool> hover = null)
        {
            Unit = unit;
            onClick = click;
            onHover = hover;
            var rt = body.rectTransform;
            float s = unit.IsAlly ? allyBodyScale : 1f;
            rt.localScale = new Vector3(unit.IsAlly && allyBodyFlip ? -s : s, s, 1f);
            rt.anchoredPosition = bodyBasePos + (unit.IsAlly ? allyBodyOffset : Vector2.zero);
            // 도트 그림: Resources/Dot/아이디 (뱀서 천명 도트의 첫 장면). 없으면 색 네모
            string id = unit is AllyUnit al ? al.Def.Id : unit is EnemyUnit en ? en.Def.Id : null;
            var dot = id != null ? Resources.Load<Sprite>("Dot/" + id) : null;
            body.sprite = dot != null ? dot : defaultSprite;
            body.preserveAspect = dot != null;
            // 아이들 모션: 뱀서 천명과 같은 속도 (캐릭터 초당 6장, 억쇠 · 어린 억쇠 10장)
            idleFrames = id != null ? Resources.LoadAll<Sprite>("DotIdle/" + id) : null;
            if (idleFrames != null && idleFrames.Length > 1)
            {
                System.Array.Sort(idleFrames, (a, b) => string.CompareOrdinal(a.name, b.name));
                idleFps = unit.IsAlly ? 6f : 10f;
                idleTime = UnityEngine.Random.value * idleFrames.Length / idleFps; // 모두 똑같이 움직이지 않게
                body.sprite = idleFrames[0];
            }
            else idleFrames = null;
        }

        void Update()
        {
            if (idleFrames == null || Unit == null || Unit.Downed) return;
            idleTime += Time.deltaTime;
            body.sprite = idleFrames[(int)(idleTime * idleFps) % idleFrames.Length];
        }

        public void OnPointerEnter(PointerEventData e) => onHover?.Invoke(this, true);
        public void OnPointerExit(PointerEventData e) => onHover?.Invoke(this, false);

        public void Refresh(bool isCurrent, bool selectable)
        {
            var u = Unit;
            nameText.text = u.Name;
            if (body.sprite == defaultSprite)
                body.color = u.Downed ? downedColor : (u.IsAlly ? allyColor : enemyColor);
            else
                body.color = u.Downed ? new Color(0.35f, 0.35f, 0.35f, 0.6f) : Color.white;
            hpFill.fillAmount = u.MaxHp == 0 ? 0 : (float)u.Hp / u.MaxHp;
            hpText.text = u.Downed ? Texts.T("unit.01") : $"{u.Hp} / {u.MaxHp}";

            // 상태 아이콘: 있는 것만 켜고 숫자를 붙임 (나쁜 상태이상이 생기면 여기 아이콘을 더함)
            SetStatus(0, u.Block > 0, u.Block.ToString());
            SetStatus(1, u.Shield > 0, u.Shield.ToString());
            SetStatus(2, u.AttackPower != 0, u.AttackPower.ToString());
            SetStatus(3, u.SpellPower != 0, u.SpellPower.ToString());
            SetStatus(4, u.Counter > 0, u.Counter.ToString());
            SetStatus(5, u.Undying, "");
            SetStatus(6, u.CoveredBy != null, "", u.CoveredBy?.Name);
            if (shownTip >= 0) ShowStatusTip(shownTip); // 보는 중에 값이 바뀌면 글도 바꿈

            if (u is AllyUnit a)
            {
                // 덱 · 버림 · 손패 수는 따로 만들 예정 (2026-12-14 정지원). 손패는 아래 카드로 보임
                infoText.text = "";
                SetEnergy(a);
                intentRoot.SetActive(false);
            }
            else if (u is EnemyUnit e)
            {
                if (energyRoot != null) energyRoot.SetActive(false);
                infoText.text = (e.Row == Core.Data.EnemyRow.Front ? Texts.T("unit.10") : Texts.T("unit.11"))
                                + (e.Disguise != null ? Texts.T("unit.12", e.Disguise.Name) : "")
                                + (e.StolenGold > 0 ? Texts.T("unit.13", e.StolenGold) : "")
                                + (e.Phase == 2 ? Texts.T("unit.14") : "");
                if (e.Fled) hpText.text = Texts.T("unit.15");
                intentRoot.SetActive(!e.Downed && e.Intent != null);
                if (e.Intent != null)
                {
                    var tt = e.Intent.TargetType;
                    string target = tt == Core.Data.EnemyTarget.AllParty ? Texts.T("card.12")
                        : tt == Core.Data.EnemyTarget.Self ? Texts.T("card.10")
                        : tt == Core.Data.EnemyTarget.AllFoes ? Texts.T("unit.16")
                        : e.Intent.Target != null ? e.Intent.Target.Name : "?";
                    intentText.text = showIntentTarget ? $"?\n→ {target}" : "?";
                }
            }

            turnMarker.SetActive(isCurrent);
            targetGlow.enabled = selectable;
            button.interactable = selectable;
        }

        /// <summary>에너지 네모 칸: 초록 = 지금, 노랑 = 다음 차례에 더 받는 몫 (최대까지), 회색 = 빈 칸.</summary>
        void SetEnergy(AllyUnit a)
        {
            if (energyRoot == null || energyCells == null) return;
            energyRoot.SetActive(!a.Downed);
            int max = a.Def.EnergyMax;
            int next = Math.Min(max, a.Energy + a.Def.EnergyPerTurn + a.PendingEnergy); // Battle 차례 시작과 같은 계산
            for (int i = 0; i < energyCells.Length; i++)
            {
                var c = energyCells[i];
                if (c == null) continue;
                c.gameObject.SetActive(i < max);
                c.color = i < a.Energy ? energyNow : i < next ? energyNext : energyEmpty;
            }
        }

        void SetStatus(int i, bool on, string value, string tipArg = null)
        {
            statusTips[i] = on ? Texts.T("status." + StatusKeys[i], tipArg ?? value) : null;
            if (statusIcons == null || i >= statusIcons.Length || statusIcons[i] == null) return;
            statusIcons[i].SetActive(on);
            if (on && statusValues != null && i < statusValues.Length && statusValues[i] != null) statusValues[i].text = value;
        }

        /// <summary>효과 아이콘에 마우스를 올렸을 때 (StatusIconHover가 부름).</summary>
        public void ShowStatusTip(int i)
        {
            if (statusTip == null || i < 0 || i >= statusTips.Length || statusTips[i] == null) { HideStatusTip(shownTip); return; }
            shownTip = i;
            statusTipText.text = statusTips[i];
            statusTip.SetActive(true);
        }

        public void HideStatusTip(int i)
        {
            if (i != shownTip || statusTip == null) return;
            shownTip = -1;
            statusTip.SetActive(false);
        }
    }
}
