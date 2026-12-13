using Mudang.Core.Data;
using Mudang.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>
    /// 캐릭터 카드 (2026-12-14 정지원): 일러스트 + 이름 / 직업군. 대기실 아래 작은 카드와 위 자리 카드가 같은 모양.
    /// 테두리 = 직업군 색 (수호 파랑 · 공격 빨강 · 지원 초록). 자리 카드는 위에 자리 이름(전방 · 중앙 · 후방)과 주인.
    /// 일러스트는 Resources/IllustCard/캐릭터아이디 (상반신).
    /// </summary>
    public class CharacterCardView : MonoBehaviour
    {
        [SerializeField] Image frame;          // 테두리 (버튼 그림)
        [SerializeField] Image art;            // 일러스트 (안쪽 칸이 잘라 냄)
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text roleText;
        [SerializeField] TMP_Text markText;    // 그림이 없을 때 가운데 글 (「?」 · 「비어 있음」)
        [SerializeField] TMP_Text headerText;  // 자리 카드만: 전방 · 중앙 · 후방
        [SerializeField] TMP_Text ownerText;   // 자리 카드만 (멀티): 맡은 사람
        [SerializeField] Outline glow;         // 고른 카드 · 자리에 놓인 캐릭터
        [SerializeField] Color emptyColor = new Color(0.32f, 0.32f, 0.36f);

        public static Color RoleColor(ClassRole r) => r switch
        {
            ClassRole.Guardian => new Color(0.27f, 0.47f, 0.78f),
            ClassRole.Attack => new Color(0.78f, 0.27f, 0.24f),
            _ => new Color(0.30f, 0.62f, 0.36f),
        };

        public void Show(CharacterDef d)
        {
            var sp = Resources.Load<Sprite>("IllustCard/" + d.Id);
            art.sprite = sp;
            art.enabled = sp != null;
            frame.color = RoleColor(d.Role);
            Plate(true);
            nameText.text = d.Name;
            roleText.text = Korean.Name(d.Role);
            markText.text = sp != null ? "" : d.Name;
        }

        /// <summary>나중에 나올 캐릭터 자리.</summary>
        public void ShowUnknown(ClassRole role)
        {
            art.enabled = false;
            frame.color = RoleColor(role);
            Plate(true);
            nameText.text = "?";
            roleText.text = Korean.Name(role);
            markText.text = "?";
        }

        public void ShowEmpty(string text)
        {
            art.enabled = false;
            frame.color = emptyColor;
            Plate(false);
            nameText.text = "";
            roleText.text = "";
            markText.text = text;
        }

        void Plate(bool on) => nameText.transform.parent.gameObject.SetActive(on); // 이름 · 직업군 판

        public void SetHeader(string header, string owner)
        {
            if (headerText != null) headerText.text = header;
            if (ownerText != null) { ownerText.text = owner ?? ""; ownerText.gameObject.SetActive(!string.IsNullOrEmpty(owner)); }
        }

        public void SetGlow(bool on, Color color)
        {
            if (glow == null) return;
            glow.enabled = on;
            glow.effectColor = color;
        }
    }
}
