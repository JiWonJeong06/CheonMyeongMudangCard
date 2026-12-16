using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>8단계: 멀티 판 진행 규칙 (자리 주인 · 투표 · 준비 · 다시 들어오기) + 판 모습 주고받기.</summary>
    public class MultiTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            var r = GameDataLoader.Load(n => File.ReadAllText(Path.Combine(dir, n + ".csv")));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        static readonly string[] Party = { "park_gyuhyuk", "ha_young", "sim_yeore" };

        static RunHost TwoPlayers(GameDatabase db, int seed = 5)
        {
            var h = new RunHost(new RunState(db, Party, seed), new[] { 0, 0, 1 });
            h.PlayerJoined(0, "host");
            h.PlayerJoined(1, "guest");
            return h;
        }

        /// <summary>1층 (칸 1개) 전투를 이기고 보상을 넘겨 2층 고르기로.</summary>
        static void ClearFirstFloor(RunHost h)
        {
            var first = h.Run.Choices()[0];
            h.Apply(0, RunCommand.VoteNode(first.Id)); h.Apply(1, RunCommand.VoteNode(first.Id));
            foreach (var e in h.Battle.Enemies) e.Hp = 1;
            for (int step = 0; step < 200 && h.Battle.State == BattleState.Running; step++)
            {
                var b = h.Battle;
                var a = (AllyUnit)b.CurrentActor;
                int owner = a.Slot == 2 ? 1 : 0;
                var attack = a.Hand.FirstOrDefault(c => c.Def.Type == CardType.Attack && b.CantPlay(a, c) == null);
                if (attack == null) { h.Apply(owner, RunCommand.EndTurn(a.UnitId)); continue; }
                int target = attack.Def.Target == CardTarget.Chosen ? b.LivingEnemies()[0].UnitId : -1;
                if (h.Apply(owner, RunCommand.PlayCard(a.UnitId, attack.InstanceId, target)) != null) h.Apply(owner, RunCommand.EndTurn(a.UnitId));
            }
            Assert.AreEqual(BattleState.Won, h.Battle.State);
            h.Apply(0, RunCommand.Ready()); h.Apply(1, RunCommand.Ready());
            for (int m = 0; m < 3; m++) h.Apply(m == 2 ? 1 : 0, RunCommand.TakeReward(m, -1));
            Assert.AreEqual(RunPhase.ChooseNode, h.Run.Phase);
        }

        [Test]
        public void 모두_투표해야_칸이_정해지고_동률이면_방장()
        {
            var db = Db();
            RunHost h = null;
            for (int s = 1; s < 100 && h == null; s++)
            {
                var t = TwoPlayers(db, s);
                if (t.Run.Choices()[0].Next.Select(t.Run.Map.Get).Count(n => n.Type == NodeType.Battle) >= 2) h = t;   // 2층에 전투 칸 2개
            }
            ClearFirstFloor(h);   // 첫 칸은 1개라 2층에서 투표 (2026-12-16)
            var c = h.Run.Choices().Where(n => n.Type == NodeType.Battle).ToList();
            Assert.IsNull(h.Apply(0, RunCommand.VoteNode(c[0].Id)));
            Assert.AreEqual(RunPhase.ChooseNode, h.Run.Phase);
            Assert.IsNull(h.Apply(1, RunCommand.VoteNode(c[1].Id)));
            Assert.AreEqual(c[0].Id, h.Run.Current.Id);
            Assert.IsNotNull(h.Battle, "전투 칸이면 전투 시작");
        }

        [Test]
        public void 남의_캐릭터는_조작_못_함()
        {
            var h = TwoPlayers(Db());
            var c = h.Run.Choices();
            h.Apply(0, RunCommand.VoteNode(c[0].Id));
            h.Apply(1, RunCommand.VoteNode(c[0].Id));
            var actor = (AllyUnit)h.Battle.CurrentActor;
            int owner = actor.Slot == 2 ? 1 : 0;
            Assert.IsNotNull(h.Apply(1 - owner, RunCommand.EndTurn(actor.UnitId)));
            Assert.IsNull(h.Apply(owner, RunCommand.EndTurn(actor.UnitId)));
            Assert.IsNotNull(h.Apply(7, RunCommand.Ready()), "방에 없는 사람");
        }

        [Test]
        public void 나간_손님_자리는_방장이_조작하고_다시_오면_돌려받음()
        {
            var h = TwoPlayers(Db());
            Assert.IsFalse(h.Controls(0, 2));
            h.PlayerLeft(1);
            Assert.IsTrue(h.Controls(0, 2));
            h.PlayerJoined(4, "guest"); // 다시 들어오면 번호가 바뀜
            Assert.AreEqual(4, h.SlotOwner[2]);
            Assert.IsTrue(h.Controls(4, 2));
            Assert.IsFalse(h.Controls(0, 2));
        }

        [Test]
        public void 판_모습_글로_보내고_받으면_같음()
        {
            var db = Db();
            var h = TwoPlayers(db);
            var c = h.Run.Choices();
            h.Apply(0, RunCommand.VoteNode(c[0].Id));
            h.Apply(1, RunCommand.VoteNode(c[0].Id));
            var json = JsonUtility.ToJson(h.View());
            var view = JsonUtility.FromJson<RunView>(json);
            var mirror = RunState.FromView(db, view, out var battle, out var error);
            Assert.IsNull(error);
            Assert.AreEqual(h.Run.Phase, mirror.Phase);
            Assert.AreEqual(h.Battle.CurrentActor.UnitId, battle.CurrentActor.UnitId);
            foreach (var u in h.Battle.AllUnits) Assert.AreEqual(u.Hp, battle.FindUnit(u.UnitId).Hp, u.Name);
            foreach (var e in battle.Enemies) Assert.IsTrue(e.Intent == null || e.Intent.Name == "?", "적 카드 내용은 안 보냄");
            foreach (var e in h.Battle.Enemies)
            {
                var m = (EnemyUnit)battle.FindUnit(e.UnitId);
                Assert.AreEqual(e.Planned.Count, m.Planned.Count, "낼 카드 장수는 보냄");
                Assert.IsTrue(m.Planned.All(x => x.Name == "?"), "낼 카드 내용은 안 보냄");
                Assert.AreEqual(e.Row, m.Row);
                Assert.AreEqual(e.MaxHp, m.MaxHp, "장비로 늘어난 체력도 같음");
            }
            Assert.IsFalse(json.Contains("EffectScript"), "적 행동 식이 글에 없음");
            CollectionAssert.AreEqual(h.SlotOwner, view.Coop.SlotOwner);
        }

        [Test]
        public void 휴식은_모두_준비하면()
        {
            var db = Db();
            for (int s = 1; s < 300; s++)
            {
                var h = TwoPlayers(db, s);
                var rest = h.Run.Map.Nodes.FirstOrDefault(n => n.Floor == 2 && n.Type == NodeType.Rest);
                if (rest == null) continue;
                // 1층 전투를 이긴 것으로 치고 넘어감
                var first = h.Run.Map.OnFloor(1).First(n => n.Next.Contains(rest.Id));
                h.Apply(0, RunCommand.VoteNode(first.Id)); h.Apply(1, RunCommand.VoteNode(first.Id));
                foreach (var e in h.Battle.Enemies) e.Hp = 1; // 아무 공격이나 맞으면 쓰러짐
                for (int step = 0; step < 200 && h.Battle.State == BattleState.Running; step++)
                {
                    var b = h.Battle;
                    var a = (AllyUnit)b.CurrentActor;
                    int owner = a.Slot == 2 ? 1 : 0;
                    var attack = a.Hand.FirstOrDefault(c => c.Def.Type == CardType.Attack && b.CantPlay(a, c) == null);
                    if (attack == null) { h.Apply(owner, RunCommand.EndTurn(a.UnitId)); continue; }
                    int target = attack.Def.Target == CardTarget.Chosen ? b.LivingEnemies()[0].UnitId : -1;
                    if (h.Apply(owner, RunCommand.PlayCard(a.UnitId, attack.InstanceId, target)) != null) h.Apply(owner, RunCommand.EndTurn(a.UnitId));
                }
                Assert.AreEqual(BattleState.Won, h.Battle.State);
                h.Apply(0, RunCommand.Ready());
                Assert.AreEqual(RunPhase.Battle, h.Run.Phase, "한 명만 준비");
                h.Apply(1, RunCommand.Ready());
                Assert.AreEqual(RunPhase.Reward, h.Run.Phase);
                for (int m = 0; m < 3; m++) h.Apply(m == 2 ? 1 : 0, RunCommand.TakeReward(m, -1));
                h.Apply(0, RunCommand.VoteNode(rest.Id)); h.Apply(1, RunCommand.VoteNode(rest.Id));
                Assert.AreEqual(RunPhase.Rest, h.Run.Phase);
                h.Apply(1, RunCommand.Ready());
                Assert.AreEqual(RunPhase.Rest, h.Run.Phase);
                h.PlayerLeft(1); // 준비 안 한 사람이 나가면 남은 사람끼리
                h.Apply(0, RunCommand.Ready());
                Assert.AreEqual(RunPhase.ChooseNode, h.Run.Phase);
                return;
            }
            Assert.Inconclusive("2층 휴식 판 없음");
        }
    }
}
