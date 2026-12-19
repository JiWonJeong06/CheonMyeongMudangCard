using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>5단계 적 행동 테스트 (enemy_actions.csv 초안).</summary>
    public class EnemyTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            string Read(string name) => File.ReadAllText(Path.Combine(dir, name + ".csv"));
            var r = GameDataLoader.Load(Read);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        /// <summary>체력이 아주 많은 파티 (적 행동만 보려고).</summary>
        static Battle New(GameDatabase db, params string[] enemies)
        {
            var party = new[] { "park_gyuhyuk", "ha_young", "sim_yeore" }.Select((id, i) => new AllySetup
            {
                CharacterId = id, Slot = i, Hp = 9999, DeckCardIds = db.BuildStarterDeck(id),
            }).ToList();
            var b = new Battle(db, party, enemies, 7);
            foreach (var a in b.Allies) a.Hp = 9999; // 체력은 최대 체력으로 줄어들므로 만든 뒤에 넣음
            return b;
        }

        /// <summary>아군은 아무것도 안 하고 차례만 넘김. until이 참이 되면 멈춤.</summary>
        static void Pass(Battle b, System.Func<bool> until, int max = 200)
        {
            for (int i = 0; i < max && b.State == BattleState.Running && !until(); i++)
                Assert.IsNull(b.EndTurn(b.CurrentActor.UnitId));
        }

        static EnemyActionDef Action(GameDatabase db, string enemyId, string name) =>
            db.EnemyActions[enemyId].First(a => a.Name == name);

        [Test]
        public void 적_21종_모두_행동이_있음()
        {
            var db = Db();
            foreach (var e in db.Enemies.Values)
                Assert.IsTrue(db.EnemyActions.ContainsKey(e.Id) && db.EnemyActions[e.Id].Count > 0, e.Name);
        }

        [Test]
        public void 적_카드는_자기_목록_안에서_에너지만큼_고름()
        {
            var db = Db();
            var b = New(db, "mongdalgwi", "mulgwisin", "yeokgwi");
            b.Start();
            int most = 0;
            for (int i = 0; i < 30; i++)
            {
                foreach (var e in b.Enemies)
                {
                    foreach (var a in e.Planned) CollectionAssert.Contains(db.EnemyActions[e.Def.Id], a, e.Name);
                    Assert.LessOrEqual(e.Planned.Sum(a => a.Cost), Battle.EnemyEnergyMax, e.Name);
                    Assert.LessOrEqual(e.Energy, Battle.EnemyEnergyMax, e.Name);
                    Assert.LessOrEqual(e.Hand.Count, Battle.EnemyHandSize, e.Name);
                    Assert.IsNull(e.Intent, "누굴 노릴지는 미리 정하지 않음");
                    most = System.Math.Max(most, e.Planned.Count);
                }
                b.EndTurn(b.CurrentActor.UnitId);
            }
            Assert.GreaterOrEqual(most, 2, "에너지가 되면 한 차례에 여러 장");
        }

        [Test]
        public void 노림_물귀신은_뒷줄을_자주_까마귀는_약한_아군을_자주()
        {
            var db = Db();
            var b = New(db, "mulgwisin", "jeoseung_kkamagwi", "mongdalgwi");
            b.Allies[1].Hp = 10;
            b.Start();
            var pick = typeof(Battle).GetMethod("PickAllyTarget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            int Count(EnemyUnit e, Unit who)
            {
                int n = 0;
                for (int i = 0; i < 600; i++) if (pick.Invoke(b, new object[] { e, EnemyTarget.Front }) == who) n++;
                return n;
            }
            Assert.Greater(Count(b.Enemies[0], b.Allies[2]), 300, "물귀신: 뒷줄 60% + 무작위");
            Assert.Greater(Count(b.Enemies[1], b.Allies[1]), 300, "까마귀: 체력 낮은 아군 60% + 무작위");
            int front = Count(b.Enemies[2], b.Allies[0]);
            Assert.Less(front, 300, "몽달귀: 완전 무작위 (행동에 적힌 「선두」와 상관없음)");
            Assert.Greater(front, 100);
        }

        [Test]
        public void 엘리트는_뒷줄_원귀_2마리가_앞을_지킴()
        {
            var db = Db();
            var party = new[] { "park_gyuhyuk", "ha_young", "sim_yeore" }.Select((id, i) => new AllySetup
            {
                CharacterId = id, Slot = i, Hp = 999, DeckCardIds = db.BuildStarterDeck(id),
            }).ToList();
            foreach (var elite in db.Enemies.Values.Where(x => x.Tier != EnemyTier.Normal))
            {
                var b = new Battle(db, party, new[] { elite.Id }, 3, floor: 5);
                Assert.AreEqual(3, b.Enemies.Count, elite.Name);
                Assert.AreEqual(elite, b.Enemies[2].Def);
                Assert.AreEqual(EnemyRow.Back, b.Enemies[2].Row);
                for (int i = 0; i < 2; i++)
                {
                    Assert.AreEqual(EnemyRow.Front, b.Enemies[i].Row);
                    StringAssert.StartsWith("원귀", b.Enemies[i].Def.Group);
                }
                Assert.AreEqual(1, new Battle(db, party, new[] { elite.Id }, 3).Enemies.Count, "층을 모르면 (시험) 그대로");
            }
        }

        [Test]
        public void 적_장비_층에_따라()
        {
            var db = Db();
            var party = new[] { "park_gyuhyuk" }.Select((id, i) => new AllySetup
            {
                CharacterId = id, Slot = i, Hp = 999, DeckCardIds = db.BuildStarterDeck(id),
            }).ToList();
            var boss = new Battle(db, party, new[] { "eoksoe" }, 5, floor: 16).Enemies.First(e => e.IsBoss);
            Assert.AreEqual(2, boss.Equipment.Count);
            Assert.AreNotEqual(boss.Equipment[0].Slot, boss.Equipment[1].Slot);
            Assert.AreEqual(db.Enemies["eoksoe"].MaxHp + EquipStats.Sum(boss.Equipment, "max_hp"), boss.MaxHp);
            for (int seed = 1; seed < 30; seed++)
                foreach (var e in new Battle(db, party, new[] { "mongdalgwi", "agwi" }, seed, floor: 2).Enemies)
                    Assert.IsTrue(e.Equipment.All(x => x.Grade == Rarity.Common), "1~5층은 일반 장비만");
            Assert.IsEmpty(new Battle(db, party, new[] { "eoksoe" }, 5).Enemies[0].Equipment, "층을 모르면 장비 없음");
        }

        [Test]
        public void 물귀신은_후방을_노림_체력최저는_까마귀()
        {
            var db = Db();
            var b = New(db, "mulgwisin", "jeoseung_kkamagwi");
            b.Allies[1].Hp = 10; // 하영 체력이 가장 낮음
            b.Start();
            var mul = b.Enemies[0];
            mul.Intent = new EnemyIntent(Action(db, "mulgwisin", "물 뿌리기"));
            var crow = b.Enemies[1];
            Assert.AreSame(b.Allies[2], PickVia(b, mul, EnemyTarget.Back));
            Assert.AreSame(b.Allies[1], PickVia(b, crow, EnemyTarget.LowestHp));
        }

        static Unit PickVia(Battle b, EnemyUnit e, EnemyTarget t)
        {
            // 대상 고르기 규칙만 확인: 같은 대상 방식의 행동을 다시 정해 봄
            var act = new EnemyActionDef { Name = "시험", Target = t, Effects = new List<EffectStep>() };
            b.EnemyBrain = _ => new EnemyIntent(act);
            typeof(Battle).GetMethod("SetNextIntent", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(b, new object[] { e });
            return e.Intent.Target;
        }

        [Test]
        public void 야광귀_돈을_훔치고_도망치면_잃음()
        {
            var db = Db();
            var b = New(db, "yagwanggwi");
            b.EnemyBrain = e => new EnemyIntent(e.StolenCoins == 0 ? Action(db, "yagwanggwi", "신발 훔치기") : Action(db, "yagwanggwi", "달아나기"));
            b.Start();
            Pass(b, () => b.Enemies[0].Fled);
            Assert.AreEqual(15, b.CoinsStolen);
            Assert.AreEqual(BattleState.Won, b.State, "도망치면 남은 적이 없어서 승리");
        }

        [Test]
        public void 억쇠_원귀를_부르고_2단계에서_먹고_두번_행동()
        {
            var db = Db();
            var b = New(db, "eoksoe");
            var boss = b.Enemies[0];
            b.EnemyBrain = e => e == boss && e.Phase == 1 ? new EnemyIntent(Action(db, "eoksoe", "원귀 부르기")) : TempEnemyBrain.Choose(e);
            b.Start();
            Pass(b, () => b.Enemies.Count > 1);
            Assert.Greater(b.Enemies.Count, 1, "원귀가 나옴");
            Assert.LessOrEqual(b.Enemies.Count(e => e.Alive), Battle.MaxEnemies);
            var minions = b.Enemies.Where(e => e.SummonedBy == boss).ToList();
            Assert.IsTrue(minions.All(m => m.Def.Group.StartsWith("원귀")));

            boss.Hp = 100; // 체력 50% 아래
            Pass(b, () => boss.Phase == 2);
            Assert.AreEqual(2, boss.Phase);
            Assert.AreEqual(2, boss.ActionsPerRound);
            Assert.IsTrue(minions.All(m => m.Downed), "부른 원귀를 먹음");
            Assert.Greater(boss.Hp, 100, "먹은 만큼 회복");
        }

        [Test]
        public void 억쇠_2단계에서만_땅꺼짐()
        {
            var db = Db();
            var b = New(db, "eoksoe");
            b.Start();
            var boss = b.Enemies[0];
            IEnumerable<string> Deck() => boss.DrawPile.Concat(boss.Hand).Concat(boss.DiscardPile).Select(a => a.Name);
            for (int i = 0; i < 20; i++) { CollectionAssert.DoesNotContain(Deck().ToList(), "땅 꺼짐"); b.EndTurn(b.CurrentActor.UnitId); }
            boss.Hp = 100;
            Pass(b, () => boss.Phase == 2);
            CollectionAssert.Contains(Deck().ToList(), "땅 꺼짐");
            Assert.AreEqual(2, boss.ActionsPerRound, "2단계: 차례마다 에너지 +6");
        }

        [Test]
        public void 쥐_파티원으로_둔갑_체력절반이면_다른사람으로()
        {
            var db = Db();
            var b = New(db, "sontop_jwi");
            b.Start();
            var rat = b.Enemies[0];
            Assert.IsNotNull(rat.Disguise);
            Assert.IsTrue(b.Allies.Any(a => a.Def == rat.Disguise));
            Assert.IsNotEmpty(rat.MimicActions);
            var first = rat.Disguise;
            var uniqueNames = db.Cards.Values.Where(c => c.OwnerCharacterId == first.Id).Select(c => c.Name).ToList();
            Assert.IsTrue(rat.MimicActions.All(a => uniqueNames.Contains(a.Name)), "둔갑한 캐릭터의 고유 카드만 씀");
            Assert.IsTrue(rat.DrawPile.Concat(rat.Hand).All(a => rat.MimicActions.Contains(a)), "덱도 그 카드로");

            rat.Hp = 30;
            int round = b.Round;
            Pass(b, () => b.Round > round + 1);
            Assert.AreNotSame(first, rat.Disguise, "다른 아군으로 재둔갑");
            Assert.IsTrue(rat.Redisguised);
        }

        [Test]
        public void 쥐가_심여레로_둔갑하면_쓰러진_적을_부활()
        {
            var db = Db();
            var b = New(db, "sontop_jwi", "mongdalgwi");
            b.Start();
            var rat = b.Enemies[0];
            var mong = b.Enemies[1];
            mong.Hp = 0; mong.Downed = true;
            // 심여레 고유 카드 「산신의 숨」을 따라 쓴 경우를 직접 만듦
            var revive = new EnemyActionDef { Name = "산신의 숨", Target = EnemyTarget.Self, Effects = new List<EffectStep> { new EffectStep("revive_ally", new[] { "30" }) } };
            rat.Intent = new EnemyIntent(revive);
            b.EnemyBrain = e => TempEnemyBrain.Choose(e);
            Pass(b, () => mong.Alive);
            Assert.IsTrue(mong.Alive);
            Assert.AreEqual(Battle.Percent(mong.MaxHp, 30), mong.Hp);
        }

        [Test]
        public void 적_21종과_무작위로_싸워도_끝까지()
        {
            var db = Db();
            var ids = db.Enemies.Keys.ToList();
            for (int seed = 1; seed <= 42; seed++)
            {
                var rng = new System.Random(seed);
                var enemies = new List<string> { ids[seed % ids.Count] };
                int extra = rng.Next(3);
                for (int i = 0; i < extra; i++) enemies.Add(ids[rng.Next(ids.Count)]);

                var party = new[] { "shin_jihyun", "im_hoon", "lee_ara" }.Select((id, i) => new AllySetup
                {
                    CharacterId = id, Slot = i, Hp = db.Characters[id].MaxHp, DeckCardIds = db.BuildStarterDeck(id),
                }).ToList();
                var b = new Battle(db, party, enemies, seed);
                b.Start();
                for (int step = 0; step < 3000 && b.State == BattleState.Running; step++)
                {
                    var a = (AllyUnit)b.CurrentActor;
                    if (b.PendingDiscard > 0) { b.Discard(a.UnitId, a.Hand.Take(b.PendingDiscard).Select(c => c.InstanceId).ToList()); continue; }
                    var card = a.Hand.FirstOrDefault(c => b.CantPlay(a, c) == null && c.Def.Target != CardTarget.DownedAlly);
                    if (card == null) { Assert.IsNull(b.EndTurn(a.UnitId)); continue; }
                    int? target = card.Def.Target switch
                    {
                        CardTarget.Chosen => b.LivingEnemies()[0].UnitId,
                        CardTarget.ChosenAlly => a.UnitId,
                        _ => null,
                    };
                    Assert.IsNull(b.PlayCard(a.UnitId, card.InstanceId, target), card.Def.Name);
                    Assert.LessOrEqual(b.Enemies.Count(e => e.Alive), Battle.MaxEnemies);
                }
                Assert.AreNotEqual(BattleState.Running, b.State, $"seed {seed} ({string.Join(",", enemies)}): 안 끝남");
            }
        }
    }
}
