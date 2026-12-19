using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using NUnit.Framework;
using UnityEngine;
using BattleCore = Mudang.Core.Battle.Battle;

namespace Mudang.Tests
{
    /// <summary>6단계: 지도 생성 · 판 진행 · 보상 · 장비.</summary>
    public class RunTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            string Read(string name) => File.ReadAllText(Path.Combine(dir, name + ".csv"));
            var r = GameDataLoader.Load(Read);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        static readonly string[] Party = { "park_gyuhyuk", "ha_young", "sim_yeore" };

        [Test]
        public void 지도_100장_모두_규칙대로()
        {
            var db = Db();
            for (int s = 1; s <= 100; s++)
            {
                var map = MapGenerator.Generate(db, new Rng(s));
                Assert.IsNull(MapGenerator.Validate(map, db), $"seed {s}");
                Assert.AreEqual(NodeType.Rest, map.RestNode.Type);
                Assert.AreEqual(NodeType.Boss, map.BossNode.Type);
                for (int f = 1; f <= map.Floors; f++)
                {
                    int n = map.OnFloor(f).Count();
                    if (f == 1) Assert.AreEqual(1, n, $"seed {s} 첫 칸은 1개");
                    else Assert.That(n, Is.InRange(2, 4), $"seed {s} {f}층 칸 수");
                }
                // 모든 칸은 들어오는 길과 나가는 길이 있음
                foreach (var node in map.Nodes.Where(x => x.Floor < map.Floors + 2)) Assert.IsNotEmpty(node.Next, node.ToString());
                foreach (var node in map.Nodes.Where(x => x.Floor > 1)) Assert.IsTrue(map.Nodes.Any(p => p.Next.Contains(node.Id)), node.ToString());
            }
        }

        [Test]
        public void 갈수없는_칸은_거절()
        {
            var db = Db();
            var run = new RunState(db, Party, 3);
            var far = run.Map.OnFloor(5).First();
            Assert.IsNotNull(run.Choose(far.Id));
            Assert.AreEqual(RunPhase.ChooseNode, run.Phase);
            Assert.IsNull(run.Choose(run.Choices()[0].Id));
            Assert.AreEqual(RunPhase.Battle, run.Phase, "첫 칸은 일반 전투");
        }

        [Test]
        public void 첫_칸은_1개_그다음은_갈래()
        {
            var db = Db();
            for (int s = 0; s < 30; s++)
            {
                var map = MapGenerator.Generate(db, new Rng(s));
                Assert.AreEqual(1, map.OnFloor(1).Count(), $"seed {s}");
                Assert.AreEqual(map.OnFloor(2).Count(), map.OnFloor(1).First().Next.Count, "첫 칸에서 다음 층 모든 칸으로");
            }
        }

        [Test]
        public void 보상은_카드만_또는_장비만()
        {
            var db = Db();
            bool sawCards = false, sawEquip = false;
            for (int s = 0; s < 40; s++)
            {
                var run = new RunState(db, Party, s);
                run.Choose(run.Choices()[0].Id);
                var b = run.CreateBattle();
                b.Start();
                foreach (var e in b.Enemies) { e.Hp = 0; e.Downed = true; }
                typeof(BattleCore).GetMethod("CheckBattleEnd", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b, null);
                Assert.IsNull(run.FinishBattle(b));
                // 전투 하나의 보상 전체가 카드만 또는 장비만 (캐릭터마다 다르지 않음)
                var all = run.Reward.Options.SelectMany(o => o).ToList();
                bool allCards = all.All(x => x.Card != null), allEquip = all.All(x => x.Equipment != null);
                Assert.IsTrue(allCards || allEquip, $"seed {s}: 섞임");
                sawCards |= allCards; sawEquip |= allEquip;
            }
            Assert.IsTrue(sawCards && sawEquip, "둘 다 나와야 함");
        }

        [Test]
        public void 전투에서_이기면_성적만큼_엽전_오색천_영력_보상3개()
        {
            var db = Db();
            var run = new RunState(db, Party, 3);
            run.Choose(run.Choices()[0].Id);
            var b = run.CreateBattle();
            b.Start();
            foreach (var e in b.Enemies) { e.Hp = 0; e.Downed = true; } // 바로 이긴 것으로
            typeof(BattleCore).GetMethod("CheckBattleEnd", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b, null);
            Assert.AreEqual(BattleState.Won, b.State);
            Assert.IsNull(run.FinishBattle(b));
            Assert.AreEqual(RunPhase.Reward, run.Phase);
            Assert.AreEqual("S", run.Reward.Grade);
            Assert.AreEqual(db.BattleRewards["S"].coins, run.Coins); // 수치는 battle_rewards.csv
            Assert.AreEqual(db.BattleRewards["S"].cloth, run.Cloth);
            Assert.AreEqual(RunRecord.NormalScore + RunRecord.GradeSBonus, run.Record.Score[0], "영력: 일반 10 + S 10");
            Assert.AreEqual(1, run.Record.Normals);
            Assert.IsTrue(run.Reward.Options.All(o => o.Count == 3));

            int deck0 = run.Party[0].Deck.Count;
            var pick = run.Reward.Options[0][0];
            Assert.IsNull(run.TakeReward(0, 0));
            if (pick.Card != null) Assert.AreEqual(deck0 + 1, run.Party[0].Deck.Count);
            else Assert.AreSame(pick.Equipment, run.Party[0].Equipment[pick.Equipment.Slot]);
            Assert.IsNotNull(run.TakeReward(0, 1), "한 사람은 한 번만");
            Assert.IsNull(run.TakeReward(1, -1));
            Assert.IsNull(run.TakeReward(2, -1));
            Assert.AreEqual(RunPhase.ChooseNode, run.Phase);
        }

        [Test]
        public void 보상카드는_자기_고유와_직업군_공통만()
        {
            var db = Db();
            var run = new RunState(db, Party, 3);
            foreach (var m in run.Party)
                foreach (var c in run.CardPool(m))
                    Assert.IsTrue(c.OwnerCharacterId == m.Def.Id || (c.OwnerCharacterId == null && c.OwnerRole == m.Def.Role), c.Name);
        }

        [Test]
        public void 장비는_전투에서_스탯으로()
        {
            var db = Db();
            var setups = new[] { new AllySetup
            {
                CharacterId = "ha_young", Slot = 0, Hp = 65, DeckCardIds = db.BuildStarterDeck("ha_young"),
                Equipment = { db.Equipment["eq_a4"], db.Equipment["eq_w4"], db.Equipment["eq_c3"] },
            } };
            var b = new BattleCore(db, setups, new[] { "mongdalgwi" }, 1);
            b.Start();
            var a = b.Allies[0];
            Assert.AreEqual(65 + 20, a.MaxHp);
            Assert.AreEqual(13 + 2, a.Speed);
            Assert.AreEqual(db.Characters["ha_young"].Resist.Get(AttackRange.Melee, AttackKind.Magic) + 10, a.Resist.Get(AttackRange.Melee, AttackKind.Magic));
            Assert.AreEqual(3, a.AttackPower, "하영은 물리 → 공격력");
            Assert.AreEqual(3 + 1, a.Energy);
            Assert.AreEqual(5 + 1, a.Hand.Count);
        }

        [Test]
        public void 휴식은_30퍼센트_회복()
        {
            var db = Db();
            for (int s = 1; s < 200; s++)
            {
                var run = new RunState(db, Party, s);
                var rest = run.Map.Nodes.FirstOrDefault(n => n.Type == NodeType.Rest && n.Floor == 2);
                if (rest == null) continue;
                run.Choose(run.Map.OnFloor(1).First(n => n.Next.Contains(rest.Id)).Id);
                // 첫 전투는 건너뛰고(테스트) 휴식 칸으로
                typeof(RunState).GetProperty("Phase").SetValue(run, RunPhase.ChooseNode);
                run.Party[0].Hp = 10;
                Assert.IsNull(run.Choose(rest.Id));
                Assert.IsNull(run.Rest());
                Assert.AreEqual(10 + BattleCore.Percent(run.Party[0].MaxHp, 30), run.Party[0].Hp);
                return;
            }
            Assert.Inconclusive("2층 휴식 칸이 있는 지도를 못 찾음");
        }

        [Test]
        public void 판_30번_끝까지()
        {
            var db = Db();
            for (int seed = 1; seed <= 30; seed++)
            {
                var rng = new System.Random(seed);
                var run = new RunState(db, Party, seed);
                for (int step = 0; step < 200 && run.Phase != RunPhase.Won && run.Phase != RunPhase.Lost; step++)
                {
                    switch (run.Phase)
                    {
                        case RunPhase.ChooseNode: { var ch = run.Choices(); Assert.IsNotEmpty(ch); run.Choose(ch[rng.Next(ch.Count)].Id); break; }
                        case RunPhase.Battle:
                        {
                            var b = run.CreateBattle(); b.Start();
                            for (int i = 0; i < 4000 && b.State == BattleState.Running; i++)
                            {
                                var a = (AllyUnit)b.CurrentActor;
                                if (b.PendingDiscard > 0) { b.Discard(a.UnitId, a.Hand.Take(b.PendingDiscard).Select(c => c.InstanceId).ToList()); continue; }
                                var card = a.Hand.FirstOrDefault(c => b.CantPlay(a, c) == null && c.Def.Target != CardTarget.DownedAlly);
                                if (card == null) { b.EndTurn(a.UnitId); continue; }
                                int? t = card.Def.Target == CardTarget.Chosen ? b.LivingEnemies()[0].UnitId : card.Def.Target == CardTarget.ChosenAlly ? a.UnitId : (int?)null;
                                Assert.IsNull(b.PlayCard(a.UnitId, card.InstanceId, t));
                            }
                            Assert.IsNull(run.FinishBattle(b));
                            break;
                        }
                        case RunPhase.Reward: for (int i = 0; i < run.Party.Count; i++) if (!run.Reward.Done[i]) run.TakeReward(i, 0); break;
                        case RunPhase.Rest: run.Rest(); break;
                        case RunPhase.Shop: run.LeaveShop(); break;
                    }
                }
                Assert.That(run.Phase == RunPhase.Won || run.Phase == RunPhase.Lost, $"seed {seed}: 안 끝남");
            }
        }
    }
}
