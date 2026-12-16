using UnityEngine;

namespace Mudang.UI
{
    /// <summary>도트 마우스 커서 (2026-12-16 정지원 UI 시트, Resources/UI/cursor). 게임이 켜질 때 한 번 정한다.</summary>
    public static class PixelCursor
    {
        static readonly Vector2 Hotspot = new Vector2(8, 7);   // 붓 끝 (그림 왼쪽 위에서)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            var tex = Resources.Load<Texture2D>("UI/cursor");
            if (tex != null) Cursor.SetCursor(tex, Hotspot, CursorMode.Auto);
        }
    }
}
