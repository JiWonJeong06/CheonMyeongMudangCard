using System;
using Mudang.Core.Data;
using Mudang.Core.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>지도 칸 하나. 프리팹(Assets/Prefabs/UI/MapNodeView)에서 모양을 고친다.</summary>
    public class MapNodeView : MonoBehaviour
    {
        [SerializeField] Image background;
        [SerializeField] TMP_Text label;
        [SerializeField] Button button;
        [SerializeField] GameObject availableMark;  // 지금 갈 수 있는 칸 표시
        [SerializeField] GameObject currentMark;    // 지금 있는 칸 표시
        [SerializeField] TMP_Text voteText;         // 멀티: 이 칸에 투표한 사람

        [Header("칸 종류별 색 (일반 · 엘리트 · 보스 · 카드 상점 · 장비 상점 · 휴식)")]
        [SerializeField] Color[] typeColors =
        {
            new Color(0.45f, 0.45f, 0.5f), new Color(0.75f, 0.3f, 0.25f), new Color(0.55f, 0.1f, 0.15f),
            new Color(0.3f, 0.55f, 0.8f), new Color(0.55f, 0.4f, 0.8f), new Color(0.3f, 0.65f, 0.4f),
        };
        [SerializeField] Color visitedTint = new Color(0.5f, 0.5f, 0.5f, 1f);

        public MapNode Node { get; private set; }
        Action<MapNodeView> onClick;

        void Awake() => button.onClick.AddListener(() => onClick?.Invoke(this));

        public void Bind(MapNode node, Action<MapNodeView> click)
        {
            Node = node;
            onClick = click;
            label.text = Korean.Name(node.Type);
        }

        /// <summary>손님 PC에서 판 모습이 새로 오면 같은 칸의 새 정보로 바꿈.</summary>
        public void Rebind(MapNode node) => Node = node;

        public void SetVotes(string who)
        {
            voteText.text = who;
            voteText.gameObject.SetActive(who.Length > 0);
        }

        public void Refresh(bool available, bool current, bool visited)
        {
            var c = typeColors[Mathf.Clamp((int)Node.Type, 0, typeColors.Length - 1)];
            background.color = visited && !current ? c * visitedTint : c;
            availableMark.SetActive(available);
            currentMark.SetActive(current);
            button.interactable = available;
        }
    }
}
