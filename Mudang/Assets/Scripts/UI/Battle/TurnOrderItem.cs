using Mudang.Core.Battle;
using Mudang.UI.Title;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>
    /// 위쪽 행동 순서표의 칸 하나 (2026-12-14 정지원: 대기실 캐릭터 카드와 같은 모양).
    /// 아군 = 상반신 일러스트 + 직업군 색 테두리, 적 = 도트 그림 + 적 색 테두리. 아래 판에 이름 / 속도.
    /// 이미 움직였거나 쓰러졌으면 어둡게, 지금 차례면 금색 테두리.
    /// </summary>
    public class TurnOrderItem : MonoBehaviour
    {
        [SerializeField] Image background;     // 테두리
        [SerializeField] Image art;            // 아군 상반신 일러스트
        [SerializeField] Image dot;            // 적 도트 (일러스트가 없을 때)
        [SerializeField] TMP_Text label;       // 이름
        [SerializeField] TMP_Text speedText;
        [SerializeField] Image dim;            // 이미 움직임 · 쓰러짐
        [SerializeField] Color enemyColor = new Color(0.45f, 0.2f, 0.42f);
        [SerializeField] Color currentOutline = new Color(1f, 0.82f, 0.3f);
        [SerializeField] Outline outline;

        public void Set(Unit u, bool isCurrent, bool alreadyActed)
        {
            string id = u is AllyUnit al ? al.Def.Id : u is EnemyUnit en ? (en.Disguise != null ? en.Disguise.Id : en.Def.Id) : null;
            var illust = u.IsAlly && id != null ? Resources.Load<Sprite>("IllustCard/" + id) : null;
            art.sprite = illust;
            art.enabled = illust != null;
            var d = illust == null && id != null ? Resources.Load<Sprite>("Dot/" + id) : null;
            dot.sprite = d;
            dot.enabled = d != null;
            // 적도 직업군 색 (조금 어둡게, 아군 카드와 구별)
            background.color = u is AllyUnit a ? CharacterCardView.RoleColor(a.Def.Role)
                             : u is EnemyUnit eu ? Color.Lerp(CharacterCardView.RoleColor(eu.Disguise != null ? eu.Disguise.Role : eu.Def.Class), Color.black, 0.45f) : enemyColor;
            label.text = u.Name;
            if (speedText != null) speedText.text = Texts.T("turnorderitem.speed", u.CurSpeed);
            dim.enabled = u.Downed || alreadyActed;
            outline.enabled = isCurrent;
            outline.effectColor = currentOutline;
        }
    }
}
