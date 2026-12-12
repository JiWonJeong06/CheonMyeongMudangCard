using System.Collections.Generic;
using UnityEngine;

namespace Mudang
{
    /// <summary>
    /// 화면 글자 표 (Resources/Data/ui_texts.csv: 키,글,메모). 글을 고치려면 CSV만 고치면 된다.
    /// 글 안의 {0} {1} … 자리에 값이 들어감. 줄바꿈은 \n 으로 적음.
    /// </summary>
    public static class Texts
    {
        static Dictionary<string, string> table;

        public static string T(string key, params object[] args)
        {
            if (table == null) Load();
            if (!table.TryGetValue(key, out var text))
            {
                Debug.LogWarning("[무당] 화면 글자 표에 없는 키: " + key);
                return "#" + key;
            }
            if (args == null || args.Length == 0) return text;
            try { return string.Format(text, args); }
            catch (System.FormatException) { Debug.LogWarning("[무당] 화면 글자 형식 오류: " + key); return text; }
        }

        static void Load()
        {
            table = new Dictionary<string, string>();
            var asset = Resources.Load<TextAsset>("Data/ui_texts");
            if (asset == null) { Debug.LogError("[무당] ui_texts.csv가 없어요"); return; }
            var lines = asset.text.Replace("\r", "").Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                var cols = SplitCsv(lines[i]);
                if (cols.Count < 2 || cols[0].Length == 0) continue;
                table[cols[0]] = cols[1].Replace("\\n", "\n");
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
