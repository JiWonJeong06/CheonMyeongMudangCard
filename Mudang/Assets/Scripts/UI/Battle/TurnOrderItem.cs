using Mudang.Core.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>위쪽 행동 순서표의 칸 하나.</summary>
    public class TurnOrderItem : MonoBehaviour
    {
        [SerializeField] Image background;
        [SerializeField] TMP_Text label;
        [SerializeField] Color allyColor = new Color(0.25f, 0.4f, 0.65f);
        [SerializeField] Color enemyColor = new Color(0.6f, 0.25f, 0.25f);
        [SerializeField] Color doneColor = new Color(0.25f, 0.25f, 0.25f);
        [SerializeField] Color currentOutline = Color.yellow;
        [SerializeField] Outline outline;

        public void Set(Unit u, bool isCurrent, bool alreadyActed)
        {
            label.text = Texts.T("turnorderitem.01", u.Name, u.Speed);
            background.color = u.Downed || alreadyActed ? doneColor : (u.IsAlly ? allyColor : enemyColor);
            outline.enabled = isCurrent;
            outline.effectColor = currentOutline;
        }
    }
}
