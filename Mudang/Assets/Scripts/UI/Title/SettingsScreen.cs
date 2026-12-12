using Mudang.Run;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Mudang.UI.Title
{
    /// <summary>설정: 소리 크기 · 전체 화면 · 해상도. 바꾸는 즉시 저장.</summary>
    public class SettingsScreen : MonoBehaviour
    {
        [SerializeField] Slider volumeSlider;
        [SerializeField] TMP_Text volumeText;
        [SerializeField] Toggle fullscreenToggle;
        [SerializeField] Button resolutionPrev;
        [SerializeField] Button resolutionNext;
        [SerializeField] TMP_Text resolutionText;
        [SerializeField] Button closeButton;

        void Awake()
        {
            volumeSlider.minValue = 0; volumeSlider.maxValue = 1;
            volumeSlider.onValueChanged.AddListener(v => { GameSettings.Volume = v; Refresh(); });
            fullscreenToggle.onValueChanged.AddListener(v => GameSettings.Fullscreen = v);
            resolutionPrev.onClick.AddListener(() => { GameSettings.ResolutionIndex--; Refresh(); });
            resolutionNext.onClick.AddListener(() => { GameSettings.ResolutionIndex++; Refresh(); });
            closeButton.onClick.AddListener(() => gameObject.SetActive(false));
        }

        public void Open()
        {
            gameObject.SetActive(true);
            volumeSlider.SetValueWithoutNotify(GameSettings.Volume);
            fullscreenToggle.SetIsOnWithoutNotify(GameSettings.Fullscreen);
            Refresh();
        }

        void Refresh()
        {
            volumeText.text = Texts.T("settings.01", Mathf.RoundToInt(GameSettings.Volume * 100));
            var r = GameSettings.Resolutions[GameSettings.ResolutionIndex];
            resolutionText.text = $"{r.x} × {r.y}";
        }
    }
}
