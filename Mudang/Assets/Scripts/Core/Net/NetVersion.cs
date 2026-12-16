namespace Mudang.Core.Net
{
    /// <summary>
    /// 접속할 때 버전 확인 (보안 체크리스트: 버전이 다르면 접속 불가).
    /// 손님은 접속 요청에 「게임 이름 | 게임 버전 | 통신 버전」을 실어 보내고, 방장이 자기 것과 비교한다.
    /// 통신 버전(Protocol)은 주고받는 명령 형식이 바뀔 때 올린다.
    /// </summary>
    public static class NetVersion
    {
        public const string Game = "mudang";
        public const int Protocol = 1;

        public static string BuildPayload(string appVersion) => $"{Game}|{appVersion}|{Protocol}";

        /// <summary>문제없으면 null, 아니면 손님에게 보여 줄 이유.</summary>
        public static string Check(string payload, string hostAppVersion)
        {
            if (string.IsNullOrEmpty(payload)) return L.T("게임 정보가 없는 접속이에요.");
            var parts = payload.Split('|');
            if (parts.Length != 3 || parts[0] != Game) return L.T("천명 : 무당 접속이 아니에요.");
            if (parts[1] != hostAppVersion || parts[2] != Protocol.ToString())
                return L.F("게임 버전이 달라요. (방장 {0}, 내 버전 {1}) 같은 버전으로 맞춰 주세요.", hostAppVersion, parts[1]);
            return null;
        }
    }
}
