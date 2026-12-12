using System.Collections.Generic;
using System.Text;

namespace Mudang.Core.Data
{
    /// <summary>
    /// 엑셀에서 저장한 CSV 글을 줄 · 칸으로 나눈다.
    /// 큰따옴표로 감싼 칸(쉼표 · 줄바꿈 포함)과 엑셀의 UTF-8 표시(BOM)를 처리한다.
    /// </summary>
    public static class Csv
    {
        public static List<List<string>> Parse(string text)
        {
            var rows = new List<List<string>>();
            if (string.IsNullOrEmpty(text)) return rows;
            if (text[0] == '﻿') text = text.Substring(1);

            var row = new List<string>();
            var cell = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else cell.Append(c);
                    continue;
                }

                switch (c)
                {
                    case '"': inQuotes = true; break;
                    case ',': row.Add(cell.ToString()); cell.Clear(); break;
                    case '\r': break;
                    case '\n':
                        row.Add(cell.ToString()); cell.Clear();
                        AddIfNotBlank(rows, row);
                        row = new List<string>();
                        break;
                    default: cell.Append(c); break;
                }
            }
            row.Add(cell.ToString());
            AddIfNotBlank(rows, row);
            return rows;
        }

        /// <summary>첫 줄을 머리글로 보고, 나머지 줄을 「머리글 → 값」 표로 바꾼다.</summary>
        public static List<CsvRow> ParseWithHeader(string text)
        {
            var all = Parse(text);
            var result = new List<CsvRow>();
            if (all.Count == 0) return result;
            var header = all[0];
            for (int r = 1; r < all.Count; r++)
                result.Add(new CsvRow(header, all[r], r + 1));
            return result;
        }

        static void AddIfNotBlank(List<List<string>> rows, List<string> row)
        {
            foreach (var c in row)
                if (!string.IsNullOrWhiteSpace(c)) { rows.Add(row); return; }
        }
    }

    public sealed class CsvRow
    {
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        /// <summary>엑셀에서 보이는 줄 번호 (머리글 = 1).</summary>
        public int LineNumber { get; }

        public CsvRow(List<string> header, List<string> cells, int lineNumber)
        {
            LineNumber = lineNumber;
            for (int i = 0; i < header.Count; i++)
                values[header[i].Trim()] = i < cells.Count ? cells[i].Trim() : "";
        }

        public bool Has(string column) => values.ContainsKey(column);

        public string this[string column] => values.TryGetValue(column, out var v) ? v : "";
    }
}
