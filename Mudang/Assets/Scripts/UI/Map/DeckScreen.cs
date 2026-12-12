using Mudang.Core.Run;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Map
{
    /// <summary>덱 · 장비 보기 (지도 씬 안의 덮개).</summary>
    public class DeckScreen : MonoBehaviour
    {
        [SerializeField] DeckList deckList;
        [SerializeField] Button closeButton;

        void Awake() => closeButton.onClick.AddListener(() => gameObject.SetActive(false));

        public void Open(RunState run)
        {
            gameObject.SetActive(true);
            deckList.Bind(run, DeckListMode.View, null);
        }
    }
}
