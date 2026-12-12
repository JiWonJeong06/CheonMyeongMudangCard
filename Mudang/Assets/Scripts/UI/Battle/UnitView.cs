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
        [SerializeField] TMP_Text statusText;
        [SerializeField] TMP_Text infoText;        // 아군: 에너지 · 손패 / 적: 줄
        [SerializeField] GameObject intentRoot;    // 적의 뒤집힌 카드
        [SerializeField] TMP_Text intentText;
        [SerializeField] GameObject turnMarker;    // 지금 차례 표시
        [SerializeField] Image targetGlow;         // 고를 수 있는 대상 표시
        [SerializeField] Button button;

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

        void Awake()
        {
            defaultSprite = body.sprite;
            button.onClick.AddListener(() => onClick?.Invoke(this));
        }

        public void Bind(Unit unit, Action<UnitView> click, Action<UnitView, bool> hover = null)
        {
            Unit = unit;
            onClick = click;
            onHover = hover;
            // 도트 그림: Resources/Dot/아이디 (뱀서 천명 도트의 첫 장면). 없으면 색 네모
            string id = unit is AllyUnit al ? al.Def.Id : unit is EnemyUnit en ? en.Def.Id : null;
            var dot = id != null ? Resources.Load<Sprite>("Dot/" + id) : null;
            body.sprite = dot != null ? dot : defaultSprite;
            body.preserveAspect = dot != null;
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
            hpText.text = u.Downed ? "쓰러짐" : $"{u.Hp} / {u.MaxHp}";

            var status = "";
            if (u.Block > 0) status += $"방어도 {u.Block}  ";
            if (u.Shield > 0) status += $"보호막 {u.Shield}  ";
            if (u.AttackPower != 0) status += $"공격력 {u.AttackPower}  ";
            if (u.SpellPower != 0) status += $"주술력 {u.SpellPower}  ";
            if (u.Counter > 0) status += $"반격 {u.Counter}  ";
            if (u.Undying) status += "버팀  ";
            if (u.CoveredBy != null) status += $"{u.CoveredBy.Name}가 지킴  ";
            statusText.text = status;

            if (u is AllyUnit a)
            {
                var hand = a.Hand.Count == 0 ? "-" : string.Join(", ", a.Hand.Select(c => c.Def.Name));
                infoText.text = $"에너지 {a.Energy}/{a.Def.EnergyMax}\n덱 {a.DrawPile.Count} · 버림 {a.DiscardPile.Count}\n손패: {hand}";
                intentRoot.SetActive(false);
            }
            else if (u is EnemyUnit e)
            {
                infoText.text = (e.Row == Core.Data.EnemyRow.Front ? "앞줄" : "뒷줄")
                                + (e.Disguise != null ? $"\n{e.Disguise.Name}(으)로 둔갑" : "")
                                + (e.StolenGold > 0 ? $"\n훔친 돈 {e.StolenGold}" : "")
                                + (e.Phase == 2 ? "\n2단계 (2번 행동)" : "");
                if (e.Fled) hpText.text = "도망침";
                intentRoot.SetActive(!e.Downed && e.Intent != null);
                if (e.Intent != null)
                {
                    var tt = e.Intent.TargetType;
                    string target = tt == Core.Data.EnemyTarget.AllParty ? "아군 전체"
                        : tt == Core.Data.EnemyTarget.Self ? "자신"
                        : tt == Core.Data.EnemyTarget.AllFoes ? "적 전체"
                        : e.Intent.Target != null ? e.Intent.Target.Name : "?";
                    intentText.text = showIntentTarget ? $"?\n→ {target}" : "?";
                }
            }

            turnMarker.SetActive(isCurrent);
            targetGlow.enabled = selectable;
            button.interactable = selectable;
        }
    }
}
