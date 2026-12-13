using UnityEngine;
using UnityEngine.EventSystems;

namespace Mudang.UI.Battle
{
    /// <summary>효과 아이콘 하나. 마우스를 올리면 그 캐릭터의 UnitView가 설명 창을 띄운다.</summary>
    public class StatusIconHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [Tooltip("UnitView의 statusIcons 순서와 같은 번호")]
        [SerializeField] int index;
        [SerializeField] UnitView owner;

        public void OnPointerEnter(PointerEventData e) => owner.ShowStatusTip(index);
        public void OnPointerExit(PointerEventData e) => owner.HideStatusTip(index);
        void OnDisable() { if (owner != null) owner.HideStatusTip(index); }
    }
}
