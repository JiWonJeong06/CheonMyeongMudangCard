using Mudang.Core.Data;
using Mudang.UI.Map;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Mudang.UI.Battle
{
    /// <summary>전투 화면 오른쪽 아래 장비 칸 하나 (지금 차례 캐릭터 것). 마우스를 올리면 설명.</summary>
    public class EquipSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [SerializeField] Image frame;
        [SerializeField] TMP_Text label;
        [SerializeField] GameObject tip;
        [SerializeField] TMP_Text tipText;

        public static Color GradeColor(Rarity g) => g switch
        {
            Rarity.Rare => new Color(0.25f, 0.5f, 0.85f),
            Rarity.Epic => new Color(0.62f, 0.3f, 0.8f),
            _ => new Color(0.55f, 0.55f, 0.58f),
        };

        public void Bind(EquipSlot slot, EquipmentDef e)
        {
            frame.color = e != null ? GradeColor(e.Grade) : new Color(0.2f, 0.2f, 0.24f, 0.8f);
            label.text = e != null ? e.Name : Texts.T("battle.equip_empty", Texts.Tr(Korean.Name(slot)));
            label.color = e != null ? Color.white : new Color(1, 1, 1, 0.45f);
            tipText.text = e != null
                ? Texts.T("battle.equip_tip", Texts.Tr(Korean.Name(slot)), e.Name, Texts.Tr(Korean.Name(e.Grade)), DeckList.Fill(e.Text, e.N, e.M))
                : Texts.T("battle.equip_empty", Texts.Tr(Korean.Name(slot)));
        }

        public void OnPointerEnter(PointerEventData e) { if (tip != null) tip.SetActive(true); }
        public void OnPointerExit(PointerEventData e) { if (tip != null) tip.SetActive(false); }
        void OnDisable() { if (tip != null) tip.SetActive(false); }
    }
}
