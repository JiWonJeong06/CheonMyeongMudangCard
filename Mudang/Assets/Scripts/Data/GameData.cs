using Mudang.Core.Data;
using System.Collections.Generic;
using UnityEngine;

namespace Mudang.Data
{
    /// <summary>
    /// Unity 쪽 입구: Assets/Resources/Data/*.csv 를 읽어 GameDatabase를 한 번 만들어 둔다.
    /// 잘못 적힌 칸이 있으면 Console에 빨간 줄로 모두 보여 준다.
    /// </summary>
    public static class GameData
    {
        static GameDatabase db;

        public static GameDatabase Db => db ?? (db = Load());

        /// <summary>CSV를 고친 뒤 플레이 중에 다시 읽고 싶을 때.</summary>
        public static void Reload() => db = Load();

        static GameDatabase Load()
        {
            var result = GameDataLoader.Load(Read);
            foreach (var e in result.Errors) Debug.LogError("[데이터] " + e);
            Localize(result.Database);
            Debug.Log($"[데이터] 캐릭터 {result.Database.Characters.Count} · 카드 {result.Database.Cards.Count} · 적 {result.Database.Enemies.Count} · 적 행동 {CountActions(result.Database)} 읽음 (오류 {result.Errors.Count})");
            return result.Database;
        }

        /// <summary>
        /// 화면에 보이는 글 칸만 고른 언어로 바꿈 (2026-12-16 정지원: 영어 · 일본어). 한국어면 그대로.
        /// 소속 · 묶음처럼 서로 맞춰 보는 칸은 한국어로 둠. 캐릭터 이름은 시작 덱 열쇠라 바뀐 이름으로도 찾게 함.
        /// </summary>
        static void Localize(GameDatabase d)
        {
            if (Texts.Language == 0) return;
            string T(string s) => Texts.Tr(s);
            string CardName(string s) => s != null && s.EndsWith("+") ? T(s.Substring(0, s.Length - 1)) + "+" : T(s);

            foreach (var c in d.Characters.Values)
            {
                var ko = c.Name;
                c.Name = T(ko); c.Description = T(c.Description);
                if (c.Name != ko && d.StarterEntries.TryGetValue(ko, out var deck)) d.StarterEntries[c.Name] = deck;
            }
            var cards = new HashSet<CardDef>();
            foreach (var c in d.Cards.Values) cards.Add(c);
            foreach (var c in d.UpgradedCards.Values) cards.Add(c);
            foreach (var c in d.UltCards.Values) cards.Add(c);
            foreach (var list in d.Upgrades.Values) foreach (var c in list) cards.Add(c);
            foreach (var s in d.Skills.Values) if (s.Card != null) cards.Add(s.Card);
            foreach (var c in cards) { c.Name = CardName(c.Name); c.Text = T(c.Text); }

            foreach (var e in d.Enemies.Values) e.Name = T(e.Name);
            foreach (var list in d.EnemyActions.Values) foreach (var a in list) a.Name = T(a.Name);
            var equips = new HashSet<EquipmentDef>();
            foreach (var e in d.Equipment.Values) equips.Add(e);
            foreach (var e in d.UpgradedEquipment.Values) equips.Add(e);
            foreach (var e in equips) { e.Name = T(e.Name); e.Text = T(e.Text); }
            foreach (var s in d.Skills.Values) { s.Name = T(s.Name); s.Text = T(s.Text); s.Change = T(s.Change); }
            foreach (var c in d.Combos) c.Name = T(c.Name);
            foreach (var n in d.ShinNodes) n.Name = T(n.Name);
            for (int i = 0; i < d.Sounds.Count; i++) d.Sounds[i] = (T(d.Sounds[i].name), d.Sounds[i].weight);
            foreach (var h in d.HeroInfos)
            {
                h.Name = T(h.Name); h.Title = T(h.Title); h.Profile = T(h.Profile);
                h.Quote = T(h.Quote); h.Story = T(h.Story); h.Play = T(h.Play);
            }
        }

        static int CountActions(GameDatabase d)
        {
            int n = 0;
            foreach (var list in d.EnemyActions.Values) n += list.Count;
            return n;
        }

        static string Read(string name)
        {
            var asset = Resources.Load<TextAsset>("Data/" + name);
            if (asset == null) { Debug.LogError($"[데이터] Resources/Data/{name}.csv 가 없음"); return ""; }
            return asset.text;
        }
    }
}
