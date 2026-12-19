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
            db.Enemies["dummy"] = new EnemyDef { Id = "dummy", Name = "허수아비", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0) };
            db.Enemies["dummy2"] = new EnemyDef { Id = "dummy2", Name = "허수아비2", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Back, Resist = new Resistances(0, 0) };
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
                CharacterId = id, Slot = i, Hp = db.Characters[id].MaxHp, DeckCardIds = Enumerable.Repeat("pk1", 20).ToList(),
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

        // ---------- 무작위 여러 번 (2026-12-16 정지원) ----------

        [Test]
        public void 무작위_여러번은_적_1명에게만()
        {
            var db = Db();
            for (int seed = 0; seed < 8; seed++)
            {
                var b = New(db, new[] { "ha_young" }, new[] { "dummy", "dummy2", "dummy" });
                var c = Card(db, "t_rand" + seed, CardType.Attack, CardTarget.Random, 1, "dmg:N:6 ; fx:poison:1", 2);
                Play(b, c);
                var hit = b.Enemies.Where(e => e.Hp < e.MaxHp).ToList();
                Assert.AreEqual(1, hit.Count, "한 명만 맞음");
                Assert.IsTrue(hit[0].Has(Fx.Poison), "독도 같은 적에게");
                Assert.AreEqual(1, b.Enemies.Count(e => e.Has(Fx.Poison)));
            }
        }

        [Test]
        public void 무작위_여러번_대상이_쓰러지면_남은_타격은_버림()
        {
            var db = Db();
            db.Enemies["weak"] = new EnemyDef { Id = "weak", Name = "약한 허수아비", Tier = EnemyTier.Normal, MaxHp = 3, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0) };
            var b = New(db, new[] { "ha_young" }, new[] { "weak", "weak" });
            var c = Card(db, "t_rand_kill", CardType.Attack, CardTarget.Random, 1, "dmg:N:6", 2);
            Play(b, c);
            Assert.AreEqual(1, b.Enemies.Count(e => !e.Alive));
            Assert.AreEqual(1, b.Enemies.Count(e => e.Alive && e.Hp == e.MaxHp), "다른 적은 안 맞음");
        }

        // ---------- 게이지 ----------

        [Test]
        public void 게이지_카드는_1더하기비용_직업군_몫은_없음()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 1, "dmg:N", 3);
            var blk = Card(db, "blk", CardType.Skill, CardTarget.Self, 2, "block_self:N", 3);
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            Play(b, hit);
            Assert.AreEqual(1 + 1, a.Gauge);
            Play(b, blk);
            Assert.AreEqual(2 + 1 + 2, a.Gauge);
        }

        [Test]
        public void 게이지_여러번_때려도_카드_한장에_한번()
        {
            var db = Db();
            var multi = Card(db, "multi", CardType.Attack, CardTarget.AllEnemies, 0, "dmg:N:3", 1);
            var b = New(db, new[] { "ha_young" }, new[] { "dummy", "dummy2" });
            Play(b, multi);
            Assert.AreEqual(1 + 0, Cur(b).Gauge);
        }

        [Test]
        public void 게이지_회복이나_맞기는_더하지_않음()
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
            Assert.AreEqual(1 + 1, sim.Gauge);
            b.EndTurn(sim.UnitId);               // 허수아비가 선두(박규혁)를 때림
            Assert.AreEqual(0, park.Gauge);
        }

        [Test]
        public void 게이지가_차면_궁극기카드_비용0_쓰면_0으로_소멸()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "shin_jihyun" });
            var park = b.Allies[0];
            Assert.AreEqual(20, park.GaugeMax);
            b.AddGauge(park, 200);
            Assert.AreEqual(20, park.Gauge);
            var ult = park.Hand.Single(c => c.Def.IsUltimate);
            Assert.AreEqual(0, b.CostOf(park, ult));
            park.Energy = 0;
            Assert.IsNull(b.PlayCard(park.UnitId, ult.InstanceId));
            Assert.AreEqual(0, park.Gauge);
            Assert.AreEqual(8, park.Block);
            Assert.AreEqual(8, b.Allies[1].Block);
            Assert.AreEqual(4, E(b).Get(Fx.Weak));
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
        public void 영력_단계마다_궁극기_값이_바뀜()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "shin_jihyun" }, null, 0, 0, 2);
            var park = b.Allies[0];
            b.AddGauge(park, 80);
            var ult = park.Hand.Single(c => c.Def.IsUltimate);
            Assert.IsNull(b.PlayCard(park.UnitId, ult.InstanceId));
            Assert.AreEqual(12, b.Allies[1].Block);
            Assert.AreEqual(4, E(b).Get(Fx.Weak), "2단계: 적 전체 약화 4");
        }

        [Test]
        public void 하영_궁극기는_콤보없이_적전체_피해12()
        {
            var db = Db();
            var b = New(db, new[] { "ha_young" });
            var a = Cur(b);
            a.AttackPower = 0;
            b.AddGauge(a, 100);
            var ult = a.Hand.Single(c => c.Def.IsUltimate);
            Assert.IsNull(b.CantPlay(a, ult));
            Assert.IsNull(b.PlayCard(a.UnitId, ult.InstanceId));
            Assert.AreEqual(200 - 12, b.Enemies[0].Hp);
        }

        [Test]
        public void 궁극기_게이지_최대치는_모두_20()
        {
            var db = Db();
            foreach (var h in db.HeroInfos) Assert.AreEqual(20, db.GetSkill(h.Id, SkillKind.Ultimate, 0).GaugeMax, h.Id);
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
            b.AddGauge(park, 13);
            var m = Battle.FromSnapshot(db, b.Snapshot());
            Assert.AreEqual(13, m.Allies[0].Gauge);
            Assert.AreEqual(1, m.Allies[0].PassiveLevel);
            Assert.AreEqual(2, m.Allies[0].UltLevel);
        }

        // ---------- 패시브 ----------

        /// <summary>아직 플레이할 수 없는 캐릭터(준비 중)를 시험용으로 넣음.</summary>
        static void Fake(GameDatabase db, string id, string name, ClassRole role, AttackKind kind, int speed) =>
            db.Characters[id] = new CharacterDef { Id = id, Name = name, Role = role, Kind = kind, Range = AttackRange.Melee,
                MaxHp = 60, Speed = speed, EnergyPerTurn = 3, EnergyMax = 10, HandSize = 5, Resist = new Resistances(0, 0) };

        static EnemyUnit E(Battle b) => b.Enemies[0];

        [Test]
        public void 박규혁_아군체력_30퍼센트아래면_그아군에게_방어도_한번()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "ha_young" });
            var ha = b.Allies[1];
            ha.Hp = 20;
            b.DealDamage(E(b), ha, 5, AttackRange.Melee, AttackKind.Magic);
            Assert.Less(ha.Hp * 100, ha.MaxHp * 30);
            Assert.AreEqual(10, ha.Block);
            ha.Block = 0;
            b.DealDamage(E(b), ha, 2, AttackRange.Melee, AttackKind.Magic);
            Assert.AreEqual(0, ha.Block, "아군마다 전투 1번");
        }

        [Test]
        public void 신지현_아군전체_저항_심여레_가장낮은아군_회복()
        {
            var db = Db();
            var b = New(db, new[] { "shin_jihyun", "sim_yeore" });
            Assert.AreEqual(10, b.Allies[1].Get(Fx.PhysResistUp));
            Assert.AreEqual(10, b.Allies[1].Get(Fx.MagicResistUp));
            var shin = b.Allies[0];
            shin.Hp = 50;
            b.EndTurn(Cur(b).UnitId);
            b.EndTurn(Cur(b).UnitId);           // 새 바퀴 → 밥심 +5 (체력이 가장 낮은 신지현)
            Assert.AreEqual(55, shin.Hp);
        }

        [Test]
        public void 최환조_명사수_후방적만_피해더함()
        {
            var db = Db();
            var back = Card(db, "back", CardType.Attack, CardTarget.Back, 0, "dmg:N", 5);
            var front = Card(db, "front", CardType.Attack, CardTarget.Front, 0, "dmg:N", 5);
            var b = New(db, new[] { "choi_hwanjo" }, new[] { "dummy", "dummy2" });
            var hw = Cur(b);
            hw.AttackPower = 0;
            Play(b, back);
            Assert.AreEqual(200 - 8, b.Enemies[1].Hp);
            Play(b, front);
            Assert.AreEqual(200 - 5, b.Enemies[0].Hp);
        }

        [Test]
        public void 구원_독걸린적_피해더함()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 0, "dmg:N", 5);
            var b = New(db, new[] { "gu_yeonghyeok" });
            var a = Cur(b);
            a.SpellPower = 0;
            b.ApplyFx(E(b), Fx.Poison, 3);
            Play(b, hit);
            Assert.AreEqual(200 - 7, E(b).Hp);
        }

        [Test]
        public void 소담희_표식있는적_때리면_방어도_한바퀴2번()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 0, "dmg:N", 1);
            var b = New(db, new[] { "sodam" });
            var a = Cur(b);
            b.ApplyFx(E(b), Fx.Mark, 5);
            int block = a.Block;
            Play(b, hit); Play(b, hit); Play(b, hit);
            Assert.AreEqual(block + 6, a.Block);
        }

        [Test]
        public void 백진만_방어도가_있을때_맞으면_반격3()
        {
            var db = Db();
            var b = New(db, new[] { "baek_jinman" }, null, 10);
            var a = Cur(b);
            a.Block = 5;
            a.Shield = 5;                       // 새 바퀴 전에 맞으니 방어도 5가 남아 있음
            b.EndTurn(a.UnitId);                // 허수아비가 때림
            Assert.AreEqual(200 - 3, E(b).Hp);
        }

        [Test]
        public void 한주원_공격력_올려줄때_1더()
        {
            var db = Db();
            var pw = Card(db, "pw", CardType.Skill, CardTarget.AllAllies, 0, "power:N", 2);
            var b = New(db, new[] { "han_juwon", "ha_young" }, null, 0, 1);
            var han = b.Allies[0];
            var ha = b.Allies[1];
            b.EndTurn(ha.UnitId);               // 하영(13)이 먼저
            Assert.AreSame(han, Cur(b));
            int atk = ha.AttackPower;
            ha.Hp = 30;
            Play(b, pw);
            Assert.AreEqual(atk + 3, ha.AttackPower);
            Assert.AreEqual(33, ha.Hp, "1단계: 그 아군 회복 3");
        }

        [Test]
        public void 최랑_마법아군_마법력2()
        {
            var db = Db();
            var b = New(db, new[] { "choi_rang", "park_gyuhyuk", "ha_young" });
            var rang = b.Allies[0];
            Assert.AreEqual(2, b.Allies[1].SpellPower, "박규혁 = 마법");
            Assert.AreEqual(0, b.Allies[2].SpellPower, "하영 = 물리");
        }

        [Test]
        public void 기술_1_2단계는_바뀐점이_있음()
        {
            var db = Db();
            foreach (var s in db.Skills.Values)
                if (s.Level > 0) Assert.IsFalse(string.IsNullOrEmpty(s.Change), s.CharacterId + " " + s.Kind + " " + s.Level);
        }

        static int S(GameDatabase db, string name) => db.Sounds.FindIndex(s => s.name == name);

        static void PlayWithSound(Battle b, CardDef c, int sound)
        {
            var a = Cur(b);
            a.Energy = 10;
            var inst = Give(b, c);
            inst.Sound = sound;
            Assert.IsNull(b.PlayCard(a.UnitId, inst.InstanceId));
        }

        [Test]
        public void 콤보_덩기덕쿵이면_마지막카드_1점5배_게이지2더()
        {
            var db = Db();
            Assert.AreEqual(5, db.Sounds.Count);
            Assert.AreEqual(11, db.Combos.Count);
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 0, "dmg:N", 10);
            var b = New(db, new[] { "park_gyuhyuk" });
            var a = Cur(b);
            PlayWithSound(b, hit, S(db, "덩"));
            PlayWithSound(b, hit, S(db, "기덕"));
            int hp = E(b).Hp, gauge = a.Gauge;
            Assert.IsFalse(a.ComboThisTurn);
            PlayWithSound(b, hit, S(db, "쿵"));
            Assert.IsTrue(a.ComboThisTurn);
            Assert.AreEqual(hp - 15, E(b).Hp, "10 × 1.5");
            Assert.AreEqual(gauge + 0 + 2 + 2, a.Gauge, "비용0 + 2 + 콤보 2 (수호는 때려도 +5 없음)");
            Assert.AreEqual(0, a.Beats.Count, "콤보가 끝나면 처음부터");
        }

        [Test]
        public void 콤보는_한차례_안에서만_차례가_끝나면_끊김()
        {
            var db = Db();
            var blk = Card(db, "blk", CardType.Skill, CardTarget.Self, 0, "block_self:N", 10);
            var b = New(db, new[] { "park_gyuhyuk" });
            var a = Cur(b);
            PlayWithSound(b, blk, S(db, "덩"));
            PlayWithSound(b, blk, S(db, "덕"));
            b.EndTurn(a.UnitId);
            Assert.AreEqual(0, a.Beats.Count);
            int block = a.Block;
            PlayWithSound(b, blk, S(db, "덕"));
            Assert.AreEqual(block + 10, a.Block, "앞 차례의 덩 덕에 이어지지 않음");
            PlayWithSound(b, blk, S(db, "덕"));
            PlayWithSound(b, blk, S(db, "쿵"));          // 덕 덕 쿵 = 휘모리 가락
            Assert.AreEqual(block + 10 + 10 + 15, a.Block);
        }

        [Test]
        public void 하영_완벽주의_콤보면_에너지1_공격력2()
        {
            var db = Db();
            var blk = Card(db, "blk", CardType.Skill, CardTarget.Self, 0, "block_self:N", 1);
            var b = New(db, new[] { "ha_young" }, null, 0, 1);
            var a = Cur(b);
            PlayWithSound(b, blk, S(db, "덩"));
            PlayWithSound(b, blk, S(db, "쿵"));
            a.Energy = 5;
            int power = a.AttackPower;
            var inst = Give(b, blk); inst.Sound = S(db, "쿵");          // 덩 쿵 쿵 = 자진모리 첫가락
            Assert.IsNull(b.PlayCard(a.UnitId, inst.InstanceId));
            Assert.AreEqual(6, a.Energy);
            Assert.AreEqual(power + 2, a.AttackPower);
        }

        [Test]
        public void 소리는_뽑을때마다_확률표대로()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk" });
            var a = Cur(b);
            Assert.IsTrue(a.Hand.All(c => c.Sound >= 0), "손패 카드마다 소리");
            var count = new int[5];
            for (int i = 0; i < 4000; i++)
            {
                a.DiscardPile.AddRange(a.Hand); a.Hand.Clear();
                b.Draw(a, 1);
                count[a.Hand[0].Sound]++;
            }
            for (int s = 0; s < 5; s++)
                Assert.AreEqual(db.Sounds[s].weight / 100.0, count[s] / 4000.0, 0.03, db.Sounds[s].name);
        }
    }
}
