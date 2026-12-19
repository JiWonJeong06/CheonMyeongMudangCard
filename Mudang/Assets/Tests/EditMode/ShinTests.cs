using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using Mudang.Core.Run;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>신내림 공통 트리 (shinnaerim.csv, 16번 요약 6, 2026-12-16): 값은 더하지 않고 그 단계 값.</summary>
    public class ShinTests
    {
        static GameDatabase Db()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            var r = GameDataLoader.Load(name => File.ReadAllText(Path.Combine(dir, name + ".csv")));
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        static Battle New(GameDatabase db, ShinLevels shin)
        {
            var def = db.Characters["park_gyuhyuk"];
            var setups = new List<AllySetup> { new AllySetup { CharacterId = def.Id, Slot = 0, Hp = 999, DeckCardIds = db.BuildStarterDeck(def.Id), Shin = shin } };
            db.Enemies["dummy"] = new EnemyDef { Id = "dummy", Name = "허수아비", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0) };
            var enemy = new List<string> { "dummy" }; // 느린 허수아비: 아군이 먼저 움직임
            var b = new Battle(db, setups, enemy, 7);
            b.Start();
            return b;
        }

        [Test]
        public void 단계값은_더하지_않고_바꿈()
        {
            var db = Db();
            Assert.AreEqual(8, db.ShinNodes.Count); // 공통 6 + 패시브 · 궁극기
            var s = new ShinLevels { Hp = 3, Resist = 4, Block = 2 };
            Assert.AreEqual(15, db.ShinValue(s, "hp"));       // 5+10+15 가 아니라 15
            Assert.AreEqual(15, db.ShinValue(s, "resist"));
            Assert.AreEqual(8, db.ShinValue(s, "block"));
            Assert.AreEqual(0, db.ShinValue(new ShinLevels(), "hp"));
            var big = db.CleanShin(new ShinLevels { Hp = 99, Passive = 5, Speed = -1 });
            Assert.AreEqual(5, big.Hp);
            Assert.AreEqual(2, big.Passive);
            Assert.AreEqual(0, big.Speed);
        }

        [Test]
        public void 영력_포인트로_한_단계씩_올리고_초기화()
        {
            var db = Db();
            var m = new MetaData();
            Assert.AreEqual(0, MetaData.LevelOf(199));
            Assert.AreEqual(1, MetaData.LevelOf(200));
            Assert.AreEqual(2, MetaData.LevelOf(200 + 224));
            Assert.AreEqual(30, MetaData.LevelOf(99999999));
            Assert.AreEqual(2, MetaData.PlusOf(10));
            Assert.IsNotNull(m.BuyShin(db, "im_hoon", "hp"), "잠긴 캐릭터");
            m.Heroes.Add(new MetaData.HeroSave { Id = "park_gyuhyuk", Score = 0 });
            Assert.IsNotNull(m.BuyShin(db, "park_gyuhyuk", "hp"), "포인트 없음");
            int score = 0; for (int lv = 1; lv <= 10; lv++) score += MetaData.Need(lv);
            m.Heroes[0].Score = score;                                 // 10레벨: 포인트 10, 포인트+ 2
            Assert.IsNull(m.BuyShin(db, "park_gyuhyuk", "hp"));       // 1
            Assert.IsNull(m.BuyShin(db, "park_gyuhyuk", "hp"));       // 3
            Assert.IsNull(m.BuyShin(db, "park_gyuhyuk", "hp"));       // 5 → 모두 9
            Assert.AreEqual((1, 2), m.Free(db, "park_gyuhyuk"));
            Assert.IsNotNull(m.BuyShin(db, "park_gyuhyuk", "hp"), "포인트 모자람 (7)");
            Assert.IsNull(m.BuyShin(db, "park_gyuhyuk", "ult"));
            Assert.IsNull(m.BuyShin(db, "park_gyuhyuk", "ult"));
            Assert.IsNotNull(m.BuyShin(db, "park_gyuhyuk", "passive"), "포인트+ 모자람");
            var again = MetaData.Clean(JsonUtility.FromJson<MetaData>(JsonUtility.ToJson(m)), db);
            Assert.AreEqual(2, again.ShinOf("park_gyuhyuk").Ult);
            Assert.AreEqual(3, again.ShinOf("park_gyuhyuk").Hp);
            again.ResetPoints("park_gyuhyuk");
            Assert.AreEqual((10, 2), again.Free(db, "park_gyuhyuk"));
        }

        [Test]
        public void 전투에_공통_트리_적용()
        {
            var db = Db();
            var def = db.Characters["park_gyuhyuk"];
            var plain = New(db, null).Allies[0];
            var b = New(db, new ShinLevels { Hp = 2, Power = 3, Speed = 1, Energy = 2, Resist = 1, Block = 3, Passive = 1, Ult = 2 });
            var a = b.Allies[0];
            Assert.AreEqual(plain.MaxHp + 10, a.MaxHp);
            Assert.AreEqual(plain.Speed + 1, a.Speed);
            Assert.AreEqual(plain.Resist.Physical + 2, a.Resist.Physical);
            Assert.AreEqual(1, a.PassiveLevel);
            Assert.AreEqual(2, a.UltLevel);
            int power = def.Kind == AttackKind.Magic ? a.SpellPower - plain.SpellPower : a.AttackPower - plain.AttackPower;
            Assert.AreEqual(3, power);
            Assert.AreEqual(plain.Block + 12, a.Block, "시작 방어도 12 (첫 바퀴)");
            Assert.AreEqual(plain.Energy + 2, a.Energy, "첫 차례 에너지 +2");
        }

        [Test]
        public void 판_시작에_최대_체력과_저장()
        {
            var db = Db();
            var run = new RunState(db, new List<string> { "park_gyuhyuk", "ha_young", "han_juwon" }, 3);
            int before = run.Party[0].MaxHp;
            run.SetShin(id => id == "park_gyuhyuk" ? new ShinLevels { Hp = 5 } : new ShinLevels());
            Assert.AreEqual(before + 25, run.Party[0].MaxHp);
            Assert.AreEqual(run.Party[0].MaxHp, run.Party[0].Hp);
            var loaded = RunState.FromSave(db, JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(run.ToSave())), out var error);
            Assert.IsNull(error);
            Assert.AreEqual(before + 25, loaded.Party[0].MaxHp);
        }
    }
}
