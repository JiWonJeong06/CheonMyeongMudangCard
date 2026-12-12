using UnityEngine;

namespace Mudang.Network
{
    /// <summary>
    /// 3단계 연결 시험용 임시 화면 (OnGUI). 실제 「시작 방식」 · 「대기실」 화면이 생기면 지운다.
    /// </summary>
    public class NetTestPanel : MonoBehaviour
    {
        string codeInput = "";
        GUIStyle big;

        void OnGUI()
        {
            var sm = SessionManager.Instance;
            if (sm == null) return;
            big ??= new GUIStyle(GUI.skin.label) { fontSize = 22 };
            var button = new GUIStyle(GUI.skin.button) { fontSize = 20 };
            var field = new GUIStyle(GUI.skin.textField) { fontSize = 22 };

            GUILayout.BeginArea(new Rect(40, 40, 700, 900));
            GUILayout.Label($"천명 : 무당 — 연결 시험 (버전 {Application.version})", big);
            GUILayout.Space(10);

            GUI.enabled = !sm.IsBusy && !sm.InSession;
            if (GUILayout.Button("방 만들기", button, GUILayout.Height(50))) _ = sm.HostAsync();
            GUILayout.BeginHorizontal();
            codeInput = GUILayout.TextField(codeInput, 12, field, GUILayout.Width(300), GUILayout.Height(50));
            if (GUILayout.Button("코드로 참가", button, GUILayout.Height(50))) _ = sm.JoinAsync(codeInput);
            GUILayout.EndHorizontal();

            GUI.enabled = sm.InSession && !sm.IsBusy;
            if (GUILayout.Button("나가기", button, GUILayout.Height(40))) _ = sm.LeaveAsync();
            GUI.enabled = true;

            GUILayout.Space(10);
            if (sm.InSession)
            {
                GUILayout.Label($"초대 코드: {sm.JoinCode}", big);
                GUILayout.Label($"{(sm.IsHost ? "방장" : "손님")} · 방 인원 {sm.PlayerCount}/{SessionManager.MaxPlayers}", big);
            }
            if (sm.IsBusy) GUILayout.Label("처리 중…", big);

            GUILayout.Space(10);
            foreach (var m in sm.Messages) GUILayout.Label(m, big);
            GUILayout.EndArea();
        }
    }
}
