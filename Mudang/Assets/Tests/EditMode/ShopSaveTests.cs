using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>7단계: 상점 · 카드 강화 · 저장.</summary>
    public class ShopSaveTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            var r = GameDataLoader.Load(n => File.ReadAllText(Path.Combine(dir, n + ".csv")));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        static readonly string[] Party = { "park_gyuhyuk", "ha_young", "sim_yeore" };

        /// <summary>2층에 상점이 있는 판을 찾아 1층 전투는 건너뛰고 상점에 들어감.</summary>
        static RunState AtShop(GameDatabase db, NodeType type)
        {
            for (int s = 1; s < 1000; s++)
            {
                var run = new RunState(db, Party, s);
                var shop = run.Map.Nodes.FirstOrDefault(n => n.Floor == 2 && n.Type == type);
                if (shop == null) continue;
                run.Choose(run.Map.OnFloor(1).First(n => n.Next.Contains(shop.Id)).Id);
                typeof(RunState).GetProperty("Phase").SetValue(run, RunPhase.ChooseNode);
                run.Coins = 1000; run.Cloth = 1000;
                Assert.IsNull(run.Choose(shop.Id));
                return run;
            }
            Assert.Fail("상점 판을 못 찾음");
            return null;
        }

        [Test]
        public void 고유_카드는_강화하지_않음()
        {
            var db = Db();
            Assert.AreEqual(0, db.UpgradedCards.Count);
        }

        [Test]
        public void 카드_상점_사기_팔기_강화()
        {
            var run = AtShop(Db(), NodeType.CardShop);
            Assert.AreEqual(6, run.Shop.Items.Count);
            var item = run.Shop.Items[0];
            var m = run.Party[item.MemberIndex];
            int deck = m.Deck.Count;
            Assert.IsNull(run.BuyCard(0));
            Assert.AreEqual(deck + 1, m.Deck.Count);
            Assert.AreEqual(1000 - item.Price, run.Coins);
            Assert.IsNotNull(run.BuyCard(0), "같은 물건 두 번");

            var tank = run.Party[0];
            Assert.IsNotNull(run.UpgradeCard(0, 0, "A"), "고유 카드 강화");

            while (tank.Deck.Count > run.MinDeck) Assert.IsNull(run.SellCard(0, 0));
            Assert.IsNotNull(run.SellCard(0, 0), "최소 덱 아래로");
        }

        [Test]
        public void 장비_상점_사기_팔기()
        {
            var run = AtShop(Db(), NodeType.EquipShop);
            var item = run.Shop.Items[0];
            Assert.IsNull(run.BuyEquipment(0, 1));
            Assert.AreSame(item.Equipment, run.Party[1].Equipment[item.Equipment.Slot]);
            Assert.AreEqual(1000 - item.Price, run.Cloth);
            Assert.IsNull(run.SellEquipment(1, item.Equipment.Slot));
            Assert.AreEqual(1000 - item.Price + run.EquipSellPrice(item.Equipment), run.Cloth);
            Assert.IsNotNull(run.BuyCard(0), "장비 상점에서 카드");
        }

        [Test]
        public void 장비_등급_올리기_오색천()
        {
            var db = Db();
            var run = AtShop(db, NodeType.EquipShop);
            var basic = db.Equipment["eq_w1"];
            typeof(RunState).GetMethod("Equip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(run, new object[] { run.Party[0], basic });
            int cloth = run.Cloth;
            Assert.IsNull(run.UpgradeEquipment(0, EquipSlot.Weapon));
            var up = run.Party[0].Equipment[EquipSlot.Weapon];
            Assert.AreEqual("eq_w1+", up.Id);
            Assert.AreEqual(Rarity.Rare, up.Grade);
            Assert.AreEqual(2, up.N);
            Assert.AreEqual(cloth - run.EquipUpgradePrice(basic), run.Cloth);
            Assert.IsNull(run.UpgradeEquipment(0, EquipSlot.Weapon));
            Assert.AreEqual(Rarity.Epic, run.Party[0].Equipment[EquipSlot.Weapon].Grade);
            Assert.IsNotNull(run.UpgradeEquipment(0, EquipSlot.Weapon), "영웅 위로는 못 올림");
            // 저장 · 불러오기에도 강화한 장비가 남음
            run.LeaveShop();
            var back = RunState.FromSave(db, JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(run.ToSave())), out var err);
            Assert.IsNull(err);
            Assert.AreEqual("eq_w1++", back.Party[0].Equipment[EquipSlot.Weapon].Id);
        }

        /// <summary>일시정지 [다시하기] (2026-12-16): 저장한 판을 다시 읽어 같은 칸을 고르면 지금 판과 같은 적 · 같은 손패.</summary>
        [Test]
        public void 저장한_판에서_같은_칸을_고르면_같은_전투()
        {
            var db = Db();
            var run = new RunState(db, Party, 7);
            var data = JsonUtility.ToJson(run.ToSave());
            int node = run.Choices()[0].Id;
            Assert.IsNull(run.Choose(node));
            var live = run.CreateBattle();

            var back = RunState.FromSave(db, JsonUtility.FromJson<RunSaveData>(data), out var err);
            Assert.IsNull(err);
            Assert.IsNull(back.Choose(node));
            var again = back.CreateBattle();
            Assert.AreEqual(string.Join(",", live.Enemies.Select(e => e.Def.Id)), string.Join(",", again.Enemies.Select(e => e.Def.Id)));
            var a = (AllyUnit)live.CurrentActor; var b = (AllyUnit)again.CurrentActor;
            Assert.AreEqual(a?.Name, b?.Name);
            if (a != null) Assert.AreEqual(string.Join(",", a.Hand.Select(c => c.Def.Id)), string.Join(",", b.Hand.Select(c => c.Def.Id)));
        }

        [Test]
        public void 영력_한_판에_한_번_내가_조종한_캐릭터만()
        {
            var db = Db();
            var meta = new MetaData();
            Assert.IsTrue(meta.IsUnlocked(db, "ha_young"), "기본 캐릭터");
            Assert.IsFalse(meta.IsUnlocked(db, "im_hoon"));
            var rec = new RunRecord { Heroes = { "park_gyuhyuk", "ha_young" }, Score = { 120, 80 }, Downed = { false, true }, Normals = 3, Elites = 1 };
            var kinds = new[] { AttackKind.Magic, AttackKind.Physical };
            var r = meta.ApplyRun(db, 7, rec, kinds, i => i == 0);
            Assert.IsNotNull(r);
            Assert.AreEqual(120, r.Value.score);
            Assert.IsNull(meta.ApplyRun(db, 7, rec, kinds, i => true), "같은 판 두 번");
            Assert.AreEqual(120, meta.Score("park_gyuhyuk"));
            Assert.AreEqual(0, meta.Score("ha_young"), "남이 조종한 캐릭터");
            Assert.AreEqual(3, meta.Normals);
            Assert.AreEqual(1, meta.Elites);
            var bad = MetaData.Clean(new MetaData { Normals = -5, Unlocked = { "없는", "lee_ara" } }, db);
            Assert.AreEqual(0, bad.Normals);
            CollectionAssert.AreEqual(new[] { "lee_ara" }, bad.Unlocked);
        }

        [Test]
        public void 해금_퀘스트_안쓰러지고_1장_클리어와_누적()
        {
            var db = Db();
            var meta = new MetaData();
            var kinds = new[] { AttackKind.Magic };
            var downed = new RunRecord { Heroes = { "park_gyuhyuk" }, Score = { 0 }, Downed = { true }, ClearedChapter = 1, AllS = false };
            meta.ApplyRun(db, 1, downed, kinds, i => true);
            Assert.IsFalse(meta.IsUnlocked(db, "shin_jihyun"), "쓰러짐");
            var clean = new RunRecord { Heroes = { "park_gyuhyuk" }, Score = { 0 }, Downed = { false }, ClearedChapter = 1, AllS = false };
            var r = meta.ApplyRun(db, 2, clean, kinds, i => true);
            Assert.IsTrue(meta.IsUnlocked(db, "shin_jihyun"));
            CollectionAssert.Contains(r.Value.unlocked, "shin_jihyun");
            Assert.AreEqual(100, meta.Score("park_gyuhyuk"), "1장 첫 클리어 +100");
            meta.ApplyRun(db, 3, clean, kinds, i => true);
            Assert.AreEqual(100, meta.Score("park_gyuhyuk"), "첫 클리어는 한 번");
            Assert.AreEqual((0, 15), meta.QuestProgress(db, "choi_hwanjo"));
            meta.ApplyRun(db, 4, new RunRecord { Heroes = { "park_gyuhyuk" }, Score = { 0 }, Downed = { false }, Elites = 15 }, kinds, i => true);
            Assert.IsTrue(meta.IsUnlocked(db, "choi_hwanjo"), "엘리트 누적 15");
            meta.ApplyRun(db, 5, new RunRecord { Heroes = { "park_gyuhyuk" }, Score = { 0 }, Downed = { false }, ClearedChapter = 1, AllS = true }, kinds, i => true);
            Assert.IsTrue(meta.IsUnlocked(db, "sim_yeore"), "1장 모두 S");
        }

        [Test]
        public void 저장하고_불러오면_같은_판()
        {
            var db = Db();
            var run = AtShop(db, NodeType.CardShop);
            run.LeaveShop();
            var json = JsonUtility.ToJson(run.ToSave());
            var back = RunState.FromSave(db, JsonUtility.FromJson<RunSaveData>(json), out var err);
            Assert.IsNull(err);
            Assert.AreEqual(run.Coins, back.Coins);
            CollectionAssert.AreEqual(run.Record.Score, back.Record.Score);
            Assert.AreEqual(run.Current.Id, back.Current.Id);
            CollectionAssert.AreEqual(run.Party[0].Deck, back.Party[0].Deck);
            CollectionAssert.AreEqual(run.Choices().Select(n => n.Id), back.Choices().Select(n => n.Id));
        }

        [Test]
        public void 잘못된_저장_파일은_거절()
        {
            var db = Db();
            var run = new RunState(db, Party, 3);
            string good = JsonUtility.ToJson(run.ToSave());

            RunSaveData Bad(System.Action<RunSaveData> change)
            {
                var d = JsonUtility.FromJson<RunSaveData>(good);
                change(d);
                return d;
            }
            Assert.IsNotNull(RunState.FromSave(db, JsonUtility.FromJson<RunSaveData>(good), out var ok), ok);
            Assert.IsNull(RunState.FromSave(db, Bad(d => d.Party[0].Deck.Add("없는카드")), out var e1), e1); Assert.IsNotNull(e1);
            Assert.IsNull(RunState.FromSave(db, Bad(d => d.Cloth = -1), out var e2)); Assert.IsNotNull(e2);
            Assert.IsNull(RunState.FromSave(db, Bad(d => d.Nodes[0].Next.Add(999)), out var e3)); Assert.IsNotNull(e3);
            Assert.IsNull(RunState.FromSave(db, Bad(d => d.Party[1].CharacterId = d.Party[0].CharacterId), out var e4)); Assert.IsNotNull(e4);
            Assert.IsNull(RunState.FromSave(db, Bad(d => d.Version = 99), out var e5)); Assert.IsNotNull(e5);
            Assert.IsNull(RunState.FromSave(db, null, out var e6)); Assert.IsNotNull(e6);
        }

        [Test]
        public void 강화_카드로_전투_끝까지()
        {
            var db = Db();
            var ids = db.UpgradedCards.Keys.ToList();
            var setups = Enumerable.Range(0, 3).Select(i => new AllySetup { CharacterId = Party[i], Slot = i, Hp = 80, DeckCardIds = ids }).ToList();
            for (int seed = 1; seed <= 10; seed++)
            {
                var b = new Mudang.Core.Battle.Battle(db, setups, new[] { "mongdalgwi", "mulgwisin" }, seed);
                b.Start();
                var rng = new System.Random(seed);
                for (int step = 0; step < 3000 && b.State == BattleState.Running; step++)
                {
                    var a = (AllyUnit)b.CurrentActor;
                    if (b.PendingDiscard > 0) { b.Discard(a.UnitId, a.Hand.Take(b.PendingDiscard).Select(c => c.InstanceId).ToList()); continue; }
                    var cards = a.Hand.Where(c => b.CantPlay(a, c) == null && c.Def.Target != CardTarget.DownedAlly).ToList();
                    if (cards.Count == 0) { b.EndTurn(a.UnitId); continue; }
                    var card = cards[rng.Next(cards.Count)];
                    int? t = card.Def.Target == CardTarget.Chosen ? b.LivingEnemies()[0].UnitId
                           : card.Def.Target == CardTarget.ChosenAlly ? a.UnitId : (int?)null;
                    Assert.IsNull(b.PlayCard(a.UnitId, card.InstanceId, t), card.Def.Id);
                }
                Assert.AreNotEqual(BattleState.Running, b.State, $"seed {seed}");
            }
        }
    }
}
