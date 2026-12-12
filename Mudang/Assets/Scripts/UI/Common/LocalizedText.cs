using TMPro;
using UnityEngine;

namespace Mudang
{
    /// <summary>씬 · 프리팹에 고정으로 적힌 글자를 화면 글자 표(ui_texts.csv)의 키로 채움. 코드가 나중에 바꾸는 글은 그대로 덮어씀.</summary>
    [DefaultExecutionOrder(-1000)]
    [RequireComponent(typeof(TMP_Text))]
    public class LocalizedText : MonoBehaviour
    {
        [SerializeField] string key;

        void Awake()
        {
            if (!string.IsNullOrEmpty(key)) GetComponent<TMP_Text>().text = Texts.T(key);
        }
    }
}
