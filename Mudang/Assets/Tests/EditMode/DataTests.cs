using System.IO;
using System.Linq;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>
    /// 실제 CSV 표를 읽어서 잘못 적힌 칸이 없는지, 기획 문서의 개수 · 규칙과 맞는지 확인한다.
    /// CSV를 고친 뒤 Test Runner에서 이 테스트를 돌리면 된다.
    /// </summary>
    public class DataTests
    {
        static GameDataLoader.Result Load()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            string Read(string name) => File.ReadAllText(Path.Combine(dir, name + ".csv"));
            return GameDataLoader.Load(Read);
        }

        [Test]
        public void CSV_오류_없음()
        {
            var r = Load();
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
        }

        [Test]
        public void 적은_모두_직업군이_있음()
        {
            var db = Load().Database;
            Assert.AreEqual(ClassRole.Guardian, db.Enemies["songaksi"].Class);
            Assert.AreEqual(ClassRole.Support, db.Enemies["changgwi"].Class);
            Assert.AreEqual(ClassRole.Attack, db.Enemies["eoksoe"].Class);
        }

        [Test]
        public void 캐릭터_13명_수호4_공격5_지원4()
        {
            var db = Load().Database;
            Assert.AreEqual(13, db.Characters.Count); // 2026-12-16 소담 · 구영혁 · 백진만 · 최랑 · 안동기 열림
            var expected = new System.Collections.Generic.Dictionary<ClassRole, int>
                { { ClassRole.Guardian, 4 }, { ClassRole.Attack, 5 }, { ClassRole.Support, 4 } };
            foreach (var kv in expected)
            {
                var members = db.Characters.Values.Where(c => c.Role == kv.Key).ToList();
                Assert.AreEqual(kv.Value, members.Count, kv.Key.ToString());
                // 2026-12-14 정지원: 하영 마법 → 물리, 박규혁은 마법 그대로 (다시 바꿈)
            }
            Assert.AreEqual(AttackRange.Ranged, db.Characters["han_juwon"].Range);
            Assert.AreEqual(AttackRange.Melee, db.Characters["ha_young"].Range);
            Assert.AreEqual(AttackKind.Magic, db.Characters["park_gyuhyuk"].Kind);
            Assert.AreEqual(AttackKind.Physical, db.Characters["ha_young"].Kind);
        }

        [Test]
        public void 고유카드_캐릭터마다_6장()
        {
            var db = Load().Database;
            foreach (var ch in db.Characters.Values)
                Assert.AreEqual(6, db.Cards.Values.Count(c => c.OwnerCharacterId == ch.Id), ch.Name);
        }

        [Test]
        public void 공통카드_수호8_공격16_지원8()
        {
            var db = Load().Database;
            Assert.AreEqual(8, db.Cards.Values.Count(c => c.OwnerRole == ClassRole.Guardian));
            Assert.AreEqual(16, db.Cards.Values.Count(c => c.OwnerRole == ClassRole.Attack));
            Assert.AreEqual(8, db.Cards.Values.Count(c => c.OwnerRole == ClassRole.Support));
        }

        [Test]
        public void 적_일반15_엘리트5_보스1()
        {
            var db = Load().Database;
            Assert.AreEqual(15, db.Enemies.Values.Count(e => e.Tier == EnemyTier.Normal));
            Assert.AreEqual(5, db.Enemies.Values.Count(e => e.Tier == EnemyTier.Elite));
            Assert.AreEqual(1, db.Enemies.Values.Count(e => e.Tier == EnemyTier.Boss));
        }

        [Test]
        public void 시작덱_캐릭터마다_10장()
        {
            var db = Load().Database;
            foreach (var ch in db.Characters.Values)
                Assert.AreEqual(10, db.BuildStarterDeck(ch.Id).Count, ch.Name);
        }

        [Test]
        public void 부활카드_산신의숨()
        {
            var card = Load().Database.Cards["sy6"];
            Assert.AreEqual(CardTarget.DownedAlly, card.Target);
            Assert.AreEqual(2, card.Cost);
            Assert.IsTrue(card.Exhaust);
            Assert.AreEqual("revive", card.Effects[0].Op);
            Assert.AreEqual(30, card.Effects[0].Int(0, card.N, card.M));
        }

        [Test]
        public void CSV_따옴표_쉼표_줄바꿈_처리()
        {
            var rows = Csv.Parse("﻿a,b\r\n\"x, y\",\"줄\n바꿈\"\r\n");
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("x, y", rows[1][0]);
            Assert.AreEqual("줄\n바꿈", rows[1][1]);
        }

        [Test]
        public void 효과식_잘못된_조각을_찾아냄()
        {
            var errors = new System.Collections.Generic.List<string>();
            EffectScript.Parse("dmg:N ; fly:3 ; block_self:M", 5, null, errors, "test");
            Assert.AreEqual(2, errors.Count, string.Join("\n", errors)); // 모르는 효과 fly, 비어 있는 M
        }
    }
}
