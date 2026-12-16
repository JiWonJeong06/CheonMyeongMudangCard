namespace Mudang.Core
{
    /// <summary>
    /// 한국어 글을 고른 언어로 바꿈 (2026-12-16 정지원: 영어 · 일본어 추가).
    /// 한국어 문장 자체가 열쇠 (Resources/Data/lang_texts.csv). 화면 쪽(Texts)이 Lookup을 채우고,
    /// 테스트 · 데이터 검사처럼 Lookup이 없으면 한국어 그대로 돌려줌.
    /// </summary>
    public static class L
    {
        /// <summary>한국어 → 고른 언어. 없으면 한국어 그대로.</summary>
        public static System.Func<string, string> Lookup;

        public static string T(string ko) => string.IsNullOrEmpty(ko) || Lookup == null ? ko : Lookup(ko);

        /// <summary>형식 글 {0} {1} … 과 값. 글자 값(이름 · 상태 이름 등)도 함께 바꿈.</summary>
        public static string F(string koFormat, params object[] args)
        {
            if (Lookup != null && args != null)
                for (int i = 0; i < args.Length; i++)
                    if (args[i] is string s) args[i] = T(s);
            return string.Format(T(koFormat), args);
        }
    }
}
