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
        public void 적_행동은_자기_목록_안에서_고름()
        {
            var db = Db();
            var b = New(db, "mongdalgwi", "mulgwisin", "yeokgwi");
            b.Start();
            for (int i = 0; i < 30; i++)
            {
                foreach (var e in b.Enemies)
                    CollectionAssert.Contains(db.EnemyActions[e.Def.Id], e.Intent.Action, e.Name);
                b.EndTurn(b.CurrentActor.UnitId);
            }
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
            b.EnemyBrain = e => new EnemyIntent(e.StolenJade == 0 ? Action(db, "yagwanggwi", "신발 훔치기") : Action(db, "yagwanggwi", "달아나기"));
            b.Start();
            Pass(b, () => b.Enemies[0].Fled);
            Assert.AreEqual(15, b.JadeStolen);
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
            for (int i = 0; i < 20; i++) { Assert.AreNotEqual("땅 꺼짐", boss.Intent.Name); b.EndTurn(b.CurrentActor.UnitId); }
            boss.Hp = 100;
            var seen = new HashSet<string>();
            for (int i = 0; i < 40 && b.State == BattleState.Running; i++) { seen.Add(boss.Intent.Name); b.EndTurn(b.CurrentActor.UnitId); }
            Assert.Contains("땅 꺼짐", seen.ToList());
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
                    var card = a.Hand.FirstOrDefault(c => b.CostOf(a, c) <= a.Energy && c.Def.Target != CardTarget.DownedAlly);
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
