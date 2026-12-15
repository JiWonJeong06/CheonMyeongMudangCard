using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>궁극기 게이지 · 궁극기 카드 · 패시브 (14_원본, 16번 요약 3 · 4, 2026-12-16).</summary>
    public class SkillTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            var r = GameDataLoader.Load(name => File.ReadAllText(Path.Combine(dir, name + ".csv")));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            var db = r.Database;
            db.Enemies["dummy"] = new EnemyDef { Id = "dummy", Name = "허수아비", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            db.Enemies["dummy2"] = new EnemyDef { Id = "dummy2", Name = "허수아비2", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Back, Resist = new Resistances(0, 0, 0, 0) };
            return db;
        }

        static CardDef Card(GameDatabase db, string id, CardType type, CardTarget target, int cost, string script, int? n = null)
        {
            var errors = new List<string>();
            var c = new CardDef { Id = id, Name = id, Owner = "테스트", Type = type, Target = target, Cost = cost, N = n,
                                  EffectScriptText = script, Effects = EffectScript.Parse(script, n, null, errors, id) };
            Assert.IsEmpty(errors, string.Join("\n", errors));
            db.Cards[id] = c;
            return c;
        }

        static Battle New(GameDatabase db, string[] allies, string[] enemies = null, int enemyDamage = 0, int passiveLevel = 0, int ultLevel = 0)
        {
            var setups = allies.Select((id, i) => new AllySetup
            {
                CharacterId = id, Slot = i, Hp = db.Characters[id].MaxHp, DeckCardIds = Enumerable.Repeat("pg1", 20).ToList(),
                PassiveLevel = passiveLevel, UltLevel = ultLevel,
            }).ToList();
            var b = new Battle(db, setups, enemies ?? new[] { "dummy" }, 1);
            b.EnemyBrain = e => EnemyIntent.Attack("때림", EnemyTarget.Front, enemyDamage);
            b.Start();
            return b;
        }

        static AllyUnit Cur(Battle b) => (AllyUnit)b.CurrentActor;

        static int nextId = 1;
        static CardInstance Give(Battle b, CardDef c)
        {
            var inst = new CardInstance(70000 + nextId++, c);
            Cur(b).Hand.Add(inst);
            return inst;
        }

        static void Play(Battle b, CardDef c, int? target = null)
        {
            var a = Cur(b);
            a.Energy = 10;
            Assert.IsNull(b.PlayCard(a.UnitId, Give(b, c).InstanceId, target));
        }

        // ---------- 게이지 ----------

        [Test]
        public void 게이지_카드는_비용더하기2_공격은_때리면_5더()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 1, "dmg:N", 3);
            var blk = Card(db, "blk", CardType.Skill, CardTarget.Self, 2, "block_self:N", 3);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            Play(b, hit);
            Assert.AreEqual(1 + 2 + 5, a.Gauge);
            Play(b, blk);
            Assert.AreEqual(8 + 2 + 2, a.Gauge, "공격 직업군이라도 때리지 않으면 5는 없음");
        }

        [Test]
        public void 게이지_여러번_때려도_카드_한장에_한번()
        {
            var db = Db();
            var multi = Card(db, "multi", CardType.Attack, CardTarget.AllEnemies, 0, "dmg:N:3", 1);
            var b = New(db, new[] { "ha_young" }, new[] { "dummy", "dummy2" });
            Play(b, multi);
            Assert.AreEqual(0 + 2 + 5, Cur(b).Gauge);
        }

        [Test]
        public void 게이지_지원은_회복하면_5더_수호는_맞으면_5더()
        {
            var db = Db();
            var heal = Card(db, "heal", CardType.Skill, CardTarget.Self, 1, "heal:N", 5);
            var b = New(db, new[] { "park_gyuhyuk", "sim_yeore" }, null, 5);
            var park = b.Allies[0];
            var sim = b.Allies[1];
            b.EndTurn(park.UnitId);
            Assert.AreSame(sim, b.CurrentActor);
            sim.Hp -= 10;
            Play(b, heal);
            Assert.AreEqual(1 + 2 + 5, sim.Gauge);
            b.EndTurn(sim.UnitId);               // 허수아비가 선두(박규혁)를 때림
            Assert.AreEqual(5, park.Gauge);
        }

        [Test]
        public void 게이지가_차면_궁극기카드_비용0_쓰면_0으로_소멸()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "shin_jihyun" });
            var park = b.Allies[0];
            Assert.AreEqual(80, park.GaugeMax);
            b.AddGauge(park, 200);
            Assert.AreEqual(80, park.Gauge);
            var ult = park.Hand.Single(c => c.Def.IsUltimate);
            Assert.AreEqual(0, b.CostOf(park, ult));
            park.Energy = 0;
            Assert.IsNull(b.PlayCard(park.UnitId, ult.InstanceId));
            Assert.AreEqual(0, park.Gauge);
            Assert.AreEqual(10, park.Block);
            Assert.AreEqual(10, b.Allies[1].Block);
            Assert.AreEqual(2, b.Allies[1].Get(Fx.Fortify));
            Assert.IsTrue(park.ExhaustPile.Contains(ult));
            Assert.IsFalse(park.Hand.Any(c => c.Def.IsUltimate));
        }

        [Test]
        public void 궁극기카드는_차례가_끝나도_버리지_않고_다음차례에_다시()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk" });
            var park = Cur(b);
            b.AddGauge(park, 80);
            b.EndTurn(park.UnitId);
            Assert.IsFalse(park.DiscardPile.Any(c => c.Def.IsUltimate));
            Assert.AreEqual(1, park.Hand.Count(c => c.Def.IsUltimate));
        }

        [Test]
        public void 신내림_단계마다_궁극기_값이_바뀜()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "shin_jihyun" }, null, 0, 0, 2);
            var park = b.Allies[0];
            b.AddGauge(park, 80);
            var ult = park.Hand.Single(c => c.Def.IsUltimate);
            Assert.IsNull(b.PlayCard(park.UnitId, ult.InstanceId));
            Assert.AreEqual(15, b.Allies[1].Block);
            Assert.AreEqual(3, b.Allies[1].Get(Fx.Fortify));
        }

        [Test]
        public void 하영_궁극기는_콤보를_성공해야()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.AddGauge(a, 100);
            var ult = a.Hand.Single(c => c.Def.IsUltimate);
            Assert.IsNotNull(b.CantPlay(a, ult));
            a.ComboThisTurn = true;
            Assert.IsNull(b.CantPlay(a, ult));
            int before = b.Enemies[0].Hp;
            Assert.IsNull(b.PlayCard(a.UnitId, ult.InstanceId));
            Assert.Less(b.Enemies[0].Hp, before - 19);
        }

        [Test]
        public void 궁극기_게이지_최대치는_원본대로()
        {
            var db = Db();
            int Max(string id) => db.GetSkill(id, SkillKind.Ultimate, 0).GaugeMax;
            foreach (var id in new[] { "shin_jihyun", "sim_yeore", "lee_ara", "an_donggi" }) Assert.AreEqual(60, Max(id), id);
            foreach (var id in new[] { "park_gyuhyuk", "baek_jinman", "sodam", "im_hoon", "choi_hwanjo", "choi_rang", "han_juwon" }) Assert.AreEqual(80, Max(id), id);
            foreach (var id in new[] { "ha_young", "gu_yeonghyeok" }) Assert.AreEqual(100, Max(id), id);
            foreach (var h in db.HeroInfos)
                for (int l = 0; l <= 2; l++)
                {
                    Assert.IsNotNull(db.Skills.GetValueOrDefault(SkillDef.Key(h.Id, SkillKind.Passive, l)), h.Id + " 패시브 " + l);
                    Assert.IsNotNull(db.Skills.GetValueOrDefault(SkillDef.Key(h.Id, SkillKind.Ultimate, l)), h.Id + " 궁극기 " + l);
                }
        }

        [Test]
        public void 판모습에_게이지_실림()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk" }, null, 0, 1, 2);
            var park = Cur(b);
            b.AddGauge(park, 33);
            var m = Battle.FromSnapshot(db, b.Snapshot());
            Assert.AreEqual(33, m.Allies[0].Gauge);
            Assert.AreEqual(1, m.Allies[0].PassiveLevel);
            Assert.AreEqual(2, m.Allies[0].UltLevel);
        }
    }
}
