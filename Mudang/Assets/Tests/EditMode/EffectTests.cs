using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>버프 · 상태이상 (15_효과_정리.md, 2026-12-16 · 전체 임시).</summary>
    public class EffectTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            var r = GameDataLoader.Load(name => File.ReadAllText(Path.Combine(dir, name + ".csv")));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            var db = r.Database;
            db.Enemies["dummy"] = new EnemyDef { Id = "dummy", Name = "허수아비", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            db.Enemies["tough"] = new EnemyDef { Id = "tough", Name = "단단이", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(25, 25, 25, 25) };
            return db;
        }

        static CardDef Card(GameDatabase db, string id, CardType type, CardTarget target, string script, int? n = null)
        {
            var errors = new List<string>();
            var c = new CardDef { Id = id, Name = id, Owner = "테스트", Type = type, Target = target, Cost = 0, N = n,
                                  EffectScriptText = script, Effects = EffectScript.Parse(script, n, null, errors, id) };
            Assert.IsEmpty(errors, string.Join("\n", errors));
            db.Cards[id] = c;
            return c;
        }

        static AllySetup Ally(GameDatabase db, string id, int slot) => new AllySetup
        {
            CharacterId = id, Slot = slot, Hp = db.Characters[id].MaxHp, DeckCardIds = Enumerable.Repeat("pg1", 20).ToList(),
        };

        static Battle New(GameDatabase db, string[] allies, string enemy = "dummy", int enemyDamage = 0)
        {
            var b = new Battle(db, allies.Select((id, i) => Ally(db, id, i)).ToList(), new[] { enemy }, 1);
            b.EnemyBrain = e => EnemyIntent.Attack("때림", EnemyTarget.Front, enemyDamage);
            b.Start();
            return b;
        }

        static AllyUnit Cur(Battle b) => (AllyUnit)b.CurrentActor;

        static int nextId = 1;
        static void Play(Battle b, CardDef c, int? target = null)
        {
            var a = Cur(b);
            var inst = new CardInstance(50000 + nextId++, c);
            a.Hand.Add(inst);
            Assert.IsNull(b.PlayCard(a.UnitId, inst.InstanceId, target));
        }

        [Test]
        public void 출혈은_공격한_뒤_중첩만큼_피해_1씩_줄어듦()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, "dmg:N", 5);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.ApplyFx(a, Fx.Bleed, 3);
            int hp = a.Hp;
            Play(b, hit);
            Assert.AreEqual(hp - 3, a.Hp);
            Assert.AreEqual(2, a.Get(Fx.Bleed));
        }

        [Test]
        public void 독은_차례_시작에_화상은_차례_끝에()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.ApplyFx(a, Fx.Poison, 4);
            b.ApplyFx(a, Fx.Burn, 2);
            int hp = a.Hp;
            b.EndTurn(a.UnitId);           // 화상 2 → 적 차례 → 내 차례 시작 독 4
            Assert.AreEqual(hp - 2 - 4, a.Hp);
            Assert.AreEqual(1, a.Get(Fx.Burn));
            Assert.AreEqual(3, a.Get(Fx.Poison));
        }

        [Test]
        public void 취약은_저항을_내리고_저항무시가_이김()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, "dmg:N", 10);
            var b = New(db, new[] { "ha_young" }, "tough");
            var e = b.Enemies[0];
            var a = Cur(b);
            a.AttackPower = 0;

            Play(b, hit);                        // 저항 25% → 8 (7.5 반올림)
            Assert.AreEqual(192, e.Hp);
            b.ApplyFx(e, Fx.Vulnerable, 10);     // 25 - 50 = -25% → 12.5 → 13
            Play(b, hit);
            Assert.AreEqual(179, e.Hp);
            b.ApplyFx(a, Fx.Pierce, 1);          // 저항 무시 = 저항 0 → 10
            Play(b, hit);
            Assert.AreEqual(169, e.Hp);
        }

        [Test]
        public void 약화는_주는피해_줄이고_바퀴마다_2씩_줄어듦()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, "dmg:N", 10);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.ApplyFx(a, Fx.Weak, 4);            // -20%
            Play(b, hit);
            Assert.AreEqual(192, b.Enemies[0].Hp);
            b.ApplyFx(a, Fx.Weak, 20);           // 최대 10
            Assert.AreEqual(10, a.Get(Fx.Weak));
            b.EndTurn(a.UnitId);                 // 새 바퀴 → 8
            Assert.AreEqual(8, a.Get(Fx.Weak));
        }

        [Test]
        public void 기절은_이번바퀴_맨뒤로_가고_다음바퀴엔_풀림()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young", "shin_jihyun" }); // 하영 12, 신지현 10, 허수아비 1
            var shin = b.Allies[1];
            b.ApplyFx(shin, Fx.Stun, 1);
            Assert.AreSame(shin, b.TurnOrder.Last());
            Assert.AreEqual(0, shin.CurSpeed);
            b.EndTurn(Cur(b).UnitId);            // 하영 끝 → 허수아비 → 신지현
            Assert.AreSame(shin, b.CurrentActor);
            b.EndTurn(shin.UnitId);              // 새 바퀴
            Assert.IsFalse(shin.Has(Fx.Stun));
        }

        [Test]
        public void 보강이면_방어도가_새바퀴에도_남음()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            a.Block = 7;
            a.Shield = 3;
            b.ApplyFx(a, Fx.Fortify, 2);
            b.EndTurn(a.UnitId);
            Assert.AreEqual(10, a.Block, "보강: 방어도 남고 보호막이 더해짐");
            b.EndTurn(a.UnitId);
            Assert.AreEqual(10, a.Block);
            b.EndTurn(a.UnitId);
            Assert.AreEqual(0, a.Block, "보강 2바퀴가 끝나면 사라짐");
        }

        [Test]
        public void 반격효과는_맞은피해의_절반을_돌려줌()
        {
            var db = Db();
            var b = New(db, new[] { "shin_jihyun" }, "dummy", 10);
            var a = Cur(b);
            b.ApplyFx(a, Fx.Reflect, 2);
            int hp = a.Hp;
            b.EndTurn(a.UnitId);                 // 허수아비가 10 (신지현 근거리물리 저항 25% + 「월도의 저항」 12% → 6.3 → 6)
            Assert.AreEqual(hp - 6, a.Hp);
            Assert.AreEqual(200 - 3, b.Enemies[0].Hp);
        }

        [Test]
        public void 대신맞기는_다른_아군을_노린_공격을_가져감()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young", "shin_jihyun" }, "dummy", 10);
            var front = b.Allies[0];
            var guard = b.Allies[1];
            b.ApplyFx(guard, Fx.Guard, 3);
            int hp = front.Hp;
            b.EndTurn(front.UnitId);
            b.EndTurn(guard.UnitId);             // 허수아비가 선두(하영)를 노림 → 신지현이 맞음
            Assert.AreEqual(hp, front.Hp);
            Assert.Less(guard.Hp, guard.MaxHp);
        }

        [Test]
        public void 공격봉인_회복봉인은_카드를_막음()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, "dmg:N", 5);
            var heal = Card(db, "heal", CardType.Skill, CardTarget.Self, "heal:N", 5);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.ApplyFx(a, Fx.AttackSeal, 1);
            b.ApplyFx(a, Fx.HealSeal, 1);
            var c1 = new CardInstance(90001, hit); a.Hand.Add(c1);
            var c2 = new CardInstance(90002, heal); a.Hand.Add(c2);
            Assert.IsNotNull(b.PlayCard(a.UnitId, c1.InstanceId));
            Assert.IsNotNull(b.PlayCard(a.UnitId, c2.InstanceId));
        }

        [Test]
        public void 상태이상저항_100이면_안걸리고_정화는_다_지움()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            b.ApplyFx(a, Fx.StatusResist, 100, 2);
            Assert.IsFalse(b.ApplyFx(a, Fx.Poison, 5));
            b.ClearFx(a, Fx.StatusResist);
            b.ApplyFx(a, Fx.Poison, 5);
            b.ApplyFx(a, Fx.Weak, 3);
            b.ApplyFx(a, Fx.Fortify, 2);
            b.Cleanse(a);
            Assert.IsFalse(a.Has(Fx.Poison));
            Assert.IsFalse(a.Has(Fx.Weak));
            Assert.IsTrue(a.Has(Fx.Fortify), "좋은 효과는 남음");
        }

        [Test]
        public void 회복감소와_흡혈()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, "dmg:N", 10);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            a.AttackPower = 0;
            a.Hp = 30;
            b.ApplyFx(a, Fx.Lifesteal, 1);
            b.ApplyFx(a, Fx.HealDown, 10);       // 받는 회복 -50%
            Play(b, hit);
            Assert.AreEqual(35, a.Hp);
        }

        [Test]
        public void 효과식으로_걸고_판모습에도_실림()
        {
            var db = Db();
            var poison = Card(db, "poison", CardType.Skill, CardTarget.AllEnemies, "fx:poison:N ; fx_self:status_resist:25:2", 3);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            Play(b, poison);
            Assert.AreEqual(3, b.Enemies[0].Get(Fx.Poison));
            Assert.AreEqual(25, a.Get(Fx.StatusResist));
            Assert.AreEqual(2, a.FxRounds[(int)Fx.StatusResist]);
            var m = Battle.FromSnapshot(db, b.Snapshot());
            Assert.AreEqual(3, m.Enemies[0].Get(Fx.Poison));
            Assert.AreEqual(2, m.Allies[0].FxRounds[(int)Fx.StatusResist]);
        }

        [Test]
        public void 속도증가는_다음바퀴_순서에_한번()
        {
            var db = Db();
            var b = New(db, new[] { "shin_jihyun", "ha_young" }); // 하영 12 먼저
            var shin = b.Allies[0];
            b.ApplyFx(shin, Fx.SpeedUp, 5, 1);
            b.EndTurn(Cur(b).UnitId);
            b.EndTurn(Cur(b).UnitId);            // 새 바퀴: 신지현 15 > 하영 12
            Assert.AreSame(shin, b.TurnOrder[0]);
            Assert.IsFalse(shin.Has(Fx.SpeedUp), "순서를 정한 뒤 사라짐");
        }
    }
}
