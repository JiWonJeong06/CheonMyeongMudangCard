using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>
    /// 영어 · 일본어 글 표 검사 (2026-12-16 정지원: 언어 추가).
    /// ui_texts.csv (키,글,en,ja,메모) · lang_texts.csv (한국어,en,ja,메모)에서 번역이 빠지거나 {0} · N · M · \n 자리가 어긋나지 않았는지 본다.
    /// </summary>
    public class LangTests
    {
        static readonly string Dir = Path.Combine(Application.dataPath, "Resources", "Data");
        static readonly string[] Langs = { "en", "ja" };

        static List<List<string>> Rows(string name, out List<string> head)
        {
            var all = Csv.Parse(File.ReadAllText(Path.Combine(Dir, name + ".csv")));
            head = all[0].Select(h => h.Trim('﻿')).ToList();
            return all.Skip(1).Where(r => r.Count > 1 && r[0].Length > 0).ToList();
        }

        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+[^}]*\}").Cast<Match>().Select(m => m.Value).OrderBy(x => x));
        static int Count(string s, string pattern) => Regex.Matches(s, pattern).Count;
        const string NTok = "(?<![A-Za-z])N(?![A-Za-z])", MTok = "(?<![A-Za-z])M(?![A-Za-z])";

        static List<string> Check(string name, int src)
        {
            var bad = new List<string>();
            var rows = Rows(name, out var head);
            foreach (var lang in Langs)
            {
                int col = head.IndexOf(lang);
                Assert.GreaterOrEqual(col, 0, $"{name}.csv에 {lang} 열이 없음");
                foreach (var r in rows)
                {
                    string ko = r[src], t = col < r.Count ? r[col] : "";
                    if (t.Length == 0) { bad.Add($"{lang} 빈칸: {r[0]}"); continue; }
                    if (Holes(ko) != Holes(t)) bad.Add($"{lang} 자리 {{}} 다름: {r[0]}");
                    if (Count(ko, @"\\n") != Count(t, @"\\n")) bad.Add($"{lang} 줄바꿈 수 다름: {r[0]}");
                    if (name == "lang_texts" && (Count(ko, NTok) != Count(t, NTok) || Count(ko, MTok) != Count(t, MTok)))
                        bad.Add($"{lang} N · M 수 다름: {r[0]}");
                }
            }
            return bad;
        }

        [Test]
        public void 화면글_영어_일본어_빠짐없고_자리가_맞음()
        {
            var bad = Check("ui_texts", 1);
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(30)));
        }

        [Test]
        public void 데이터글_영어_일본어_빠짐없고_자리가_맞음()
        {
            var bad = Check("lang_texts", 0);
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(30)));
        }

        [Test]
        public void 화면에_보이는_데이터_글은_모두_번역표에_있음()
        {
            var keys = new HashSet<string>(Rows("lang_texts", out _).Select(r => r[0]));
            string K(string s) => s.Replace("\n", "\\n");
            var db = GameDataLoader.Load(n => File.ReadAllText(Path.Combine(Dir, n + ".csv"))).Database;
            var texts = new List<string>();
            foreach (var c in db.Characters.Values) texts.AddRange(new[] { c.Name, c.Description });
            foreach (var c in db.Cards.Values) texts.AddRange(new[] { c.Name, c.Text });
            foreach (var e in db.Enemies.Values) texts.Add(e.Name);
            foreach (var e in db.Equipment.Values) texts.AddRange(new[] { e.Name, e.Text });
            foreach (var s in db.Skills.Values) texts.AddRange(new[] { s.Name, s.Text, s.Change });
            foreach (var h in db.HeroInfos) texts.AddRange(new[] { h.Name, h.Title, h.Profile, h.Quote, h.Story, h.Play });
            foreach (var c in db.Combos) texts.Add(c.Name);
            foreach (var s in db.Sounds) texts.Add(s.name);
            var missing = texts.Where(t => !string.IsNullOrEmpty(t) && Regex.IsMatch(t, "[가-힣]") && !keys.Contains(K(t)))
                               .Distinct().ToList();
            Assert.IsEmpty(missing, "lang_texts.csv에 없는 글:\n" + string.Join("\n", missing.Take(30)));
        }

        [Test]
        public void 코드의_번역_글은_모두_번역표에_있음()
        {
            var keys = new HashSet<string>(Rows("lang_texts", out _).Select(r => r[0]));
            var missing = new List<string>();
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "Scripts", "Core"), "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "L\\.[TF]\\(\"((?:[^\"\\\\]|\\\\.)*)\""))
                {
                    var s = m.Groups[1].Value.Replace("\\\"", "\"");
                    if (Regex.IsMatch(s, "[가-힣]") && !keys.Contains(s)) missing.Add(Path.GetFileName(f) + ": " + s);
                }
            Assert.IsEmpty(missing, "lang_texts.csv에 없는 코드 글:\n" + string.Join("\n", missing.Take(30)));
        }
    }
}
