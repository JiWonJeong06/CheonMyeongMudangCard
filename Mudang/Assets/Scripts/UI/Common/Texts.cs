using System.Collections.Generic;
using UnityEngine;

namespace Mudang
{
    /// <summary>
    /// 화면 글자 표 (Resources/Data/ui_texts.csv: 키,글,en,ja,메모). 글을 고치려면 CSV만 고치면 된다.
    /// 글 안의 {0} {1} … 자리에 값이 들어감. 줄바꿈은 \n 으로 적음.
    /// 언어 (2026-12-16 정지원): 0 한국어 · 1 English · 2 日本語. 빈 칸이면 한국어로 보여 줌.
    /// 데이터 · 코드의 한국어 문장은 lang_texts.csv (한국어,en,ja,메모)에서 바꿈 → Core.L.
    /// </summary>
    public static class Texts
    {
        public static readonly string[] LanguageNames = { "한국어", "English", "日本語" };
        static readonly string[] LangColumns = { "글", "en", "ja" };

        static Dictionary<string, string> table;
        static Dictionary<string, string> tr;
        static int loadedLang = -1;

        public static int Language => Run.GameSettings.Language;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() => Core.L.Lookup = Tr;

        public static string T(string key, params object[] args)
        {
            if (table == null || loadedLang != Language) Load();
            if (!table.TryGetValue(key, out var text))
            {
                Debug.LogWarning("[무당] 화면 글자 표에 없는 키: " + key);
                return "#" + key;
            }
            if (args == null || args.Length == 0) return text;
            for (int i = 0; i < args.Length; i++) if (args[i] is string s) args[i] = Tr(s);
            try { return string.Format(text, args); }
            catch (System.FormatException) { Debug.LogWarning("[무당] 화면 글자 형식 오류: " + key); return text; }
        }

        /// <summary>한국어 문장 → 고른 언어 (데이터 이름 · 효과문 · 코드 글). 없으면 그대로.</summary>
        public static string Tr(string ko)
        {
            if (string.IsNullOrEmpty(ko)) return ko;
            if (table == null || loadedLang != Language) Load();
            if (Language == 0) return ko;
            return tr.TryGetValue(ko.Replace("\n", "\\n").Replace("\r", ""), out var t) ? t : ko;
        }

        /// <summary>같은 한국어가 자리마다 뜻이 다를 때 (예: 「일반」 = 희귀도 · 지도 칸). lang_texts에 「뜻:한국어」 줄이 있으면 그것, 없으면 Tr.</summary>
        public static string TrCtx(string context, string ko)
        {
            if (string.IsNullOrEmpty(ko)) return ko;
            if (table == null || loadedLang != Language) Load();
            if (Language == 0) return ko;
            return tr.TryGetValue(context + ":" + ko, out var t) ? t : Tr(ko);
        }

        /// <summary>언어를 바꾸고 지금 화면을 새로 그림.</summary>
        public static void SetLanguage(int lang)
        {
            Run.GameSettings.Language = lang;
            table = null; tr = null;
            Data.GameData.Reload();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            UnityEngine.SceneManagement.SceneManager.LoadScene(scene.buildIndex);
        }

        static void Load()
        {
            loadedLang = Language;
            table = new Dictionary<string, string>();
            tr = new Dictionary<string, string>();
            var asset = Resources.Load<TextAsset>("Data/ui_texts");
            if (asset == null) { Debug.LogError("[무당] ui_texts.csv가 없어요"); return; }
            var lines = asset.text.Replace("\r", "").Split('\n');
            var head = SplitCsv(lines[0].TrimStart('\uFEFF'));
            int ko = head.IndexOf("글"), col = head.IndexOf(LangColumns[loadedLang]);
            if (ko < 0) ko = 1;
            for (int i = 1; i < lines.Length; i++)
            {
                var cols = SplitCsv(lines[i]);
                if (cols.Count < 2 || cols[0].Length == 0) continue;
                string text = col >= 0 && col < cols.Count && cols[col].Length > 0 ? cols[col] : cols[ko];
                table[cols[0]] = text.Replace("\\n", "\n");
            }

            if (loadedLang == 0) return;
            var lt = Resources.Load<TextAsset>("Data/lang_texts");
            if (lt == null) { Debug.LogError("[무당] lang_texts.csv가 없어요"); return; }
            lines = lt.text.Replace("\r", "").Split('\n');
            head = SplitCsv(lines[0].TrimStart('\uFEFF'));
            int src = head.IndexOf("한국어"), dst = head.IndexOf(LangColumns[loadedLang]);
            if (src < 0 || dst < 0) return;
            for (int i = 1; i < lines.Length; i++)
            {
                var cols = SplitCsv(lines[i]);
                if (cols.Count <= dst || cols[src].Length == 0 || cols[dst].Length == 0) continue;
                tr[cols[src]] = cols[dst].Replace("\\n", "\n");
            }
        }

        /// <summary>CSV 한 줄 (따옴표 안의 쉼표 · "" 처리).</summary>
        static List<string> SplitCsv(string line)
        {
            var cols = new List<string>();
            var sb = new System.Text.StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else sb.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { cols.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            cols.Add(sb.ToString());
            return cols;
        }
    }
}
