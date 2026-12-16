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
            db.Enemies["weak"] = new EnemyDef { Id = "weak", Name = "약한 허수아비", Tier = EnemyTier.Normal, MaxHp = 3, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            var b = New(db, new[] { "ha_young" }, new[] { "weak", "weak" });
            var c = Card(db, "t_rand_kill", CardType.Attack, CardTarget.Random, 1, "dmg:N:6", 2);
            Play(b, c);
            Assert.AreEqual(1, b.Enemies.Count(e => !e.Alive));
            Assert.AreEqual(1, b.Enemies.Count(e => e.Alive && e.Hp == e.MaxHp), "다른 적은 안 맞음");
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

        // ---------- 패시브 ----------

        /// <summary>아직 플레이할 수 없는 캐릭터(준비 중)를 시험용으로 넣음.</summary>
        static void Fake(GameDatabase db, string id, string name, ClassRole role, AttackKind kind, int speed) =>
            db.Characters[id] = new CharacterDef { Id = id, Name = name, Role = role, Kind = kind, Range = AttackRange.Melee,
                MaxHp = 60, Speed = speed, EnergyPerTurn = 3, EnergyMax = 10, HandSize = 5, Resist = new Resistances(0, 0, 0, 0) };

        static EnemyUnit E(Battle b) => b.Enemies[0];

        [Test]
        public void 박규혁_리더의힘_체력절반아래면_방어도와_보강_한번()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk" });
            var park = Cur(b);
            b.DealDamage(E(b), park, 60, AttackRange.Melee, AttackKind.Magic); // 저항 25% → 45, 체력 35
            Assert.AreEqual(15, park.Block);
            Assert.AreEqual(2, park.Get(Fx.Fortify));
            b.DealDamage(E(b), park, 20, AttackRange.Melee, AttackKind.Magic);
            Assert.AreEqual(0, park.Block, "두 번째는 없음 (방어도 15가 다 막힘)");
        }

        [Test]
        public void 임훈_천연두의저항_30퍼센트아래면_회복과_다음카드비용감소()
        {
            var db = Db();
            var b = New(db, new[] { "im_hoon" });
            var im = Cur(b);
            im.Hp = 25;
            b.DealDamage(E(b), im, 10, AttackRange.Ranged, AttackKind.Magic);
            Assert.AreEqual(1, im.NextCardCostDown);
            Assert.Greater(im.Hp, 25);
            var c = Card(db, "c2", CardType.Skill, CardTarget.Self, 2, "block_self:N", 1);
            var inst = Give(b, c);
            Assert.AreEqual(1, b.CostOf(im, inst));
        }

        [Test]
        public void 최환조_명사수_거리만큼_최대3_한차례에_한번()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 0, "dmg:N", 5);
            var b = New(db, new[] { "park_gyuhyuk", "sim_yeore", "choi_hwanjo" });
            var hw = Cur(b);
            Assert.AreEqual("choi_hwanjo", hw.Def.Id);
            Assert.AreEqual(3, b.Distance(hw, E(b)), "앞의 아군 2 + 적 1");
            hw.AttackPower = 0;
            Play(b, hit);
            Assert.AreEqual(200 - 8, E(b).Hp);
            Play(b, hit);
            Assert.AreEqual(200 - 8 - 5, E(b).Hp);
        }

        [Test]
        public void 신지현은_아군저항_심여레는_매바퀴_회복()
        {
            var db = Db();
            var b = New(db, new[] { "shin_jihyun", "sim_yeore" });
            Assert.AreEqual(12, b.Allies[1].Get(Fx.ResistUp));
            var shin = b.Allies[0];
            shin.Hp = 50;
            b.EndTurn(shin.UnitId);
            b.EndTurn(b.Allies[1].UnitId);      // 새 바퀴 → 밥심 +3
            Assert.AreEqual(53, shin.Hp);
        }

        [Test]
        public void 한주원_배반자_혼자남으면_공격직업군_마법력()
        {
            var db = Db();
            var b = New(db, new[] { "park_gyuhyuk", "han_juwon" });
            var han = b.Allies[1];
            int spell = han.SpellPower;
            b.DealDamage(E(b), b.Allies[0], 999, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(ClassRole.Attack, han.RoleNow);
            Assert.AreEqual(spell + 5, han.SpellPower);
        }

        [Test]
        public void 소담희_지정한_적에게_맞으면_절반_줄어든피해만큼_보호막()
        {
            var db = Db();
            Fake(db, "sodam", "소담희", ClassRole.Guardian, AttackKind.Physical, 10);
            var b = New(db, new[] { "sodam" });
            var sd = Cur(b);
            b.DealDamage(E(b), sd, 20, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(60 - 10, sd.Hp);
            Assert.AreEqual(10, sd.Shield, "0단계: 줄어든 피해만큼 (원본)");
            b.DealDamage(E(b), sd, 20, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(60 - 10 - 20, sd.Hp, "한 차례에 1번 (보호막은 다음 바퀴에 방어도가 됨)");
        }

        [Test]
        public void 소담희_신내림2는_원래피해만큼_보호막()
        {
            var db = Db();
            Fake(db, "sodam", "소담희", ClassRole.Guardian, AttackKind.Physical, 10);
            var b = New(db, new[] { "sodam" }, passiveLevel: 2);
            var sd = Cur(b);
            b.DealDamage(E(b), sd, 20, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(60 - 10, sd.Hp);
            Assert.AreEqual(20, sd.Shield);
        }

        [Test]
        public void 기술_1_2단계는_바뀐점이_있음()
        {
            var db = Db();
            foreach (var s in db.Skills.Values)
                if (s.Level > 0) Assert.IsFalse(string.IsNullOrEmpty(s.Change), s.CharacterId + " " + s.Kind + " " + s.Level);
        }

        [Test]
        public void 백진만은_시작부터_3바퀴_반격()
        {
            var db = Db();
            Fake(db, "baek_jinman", "백진만", ClassRole.Guardian, AttackKind.Magic, 10);
            var b = New(db, new[] { "baek_jinman" });
            Assert.AreEqual(3, Cur(b).Get(Fx.Reflect));
        }

        [Test]
        public void 최랑_마법아군_마법력2()
        {
            var db = Db();
            Fake(db, "choi_rang", "최랑", ClassRole.Attack, AttackKind.Magic, 12);
            var b = New(db, new[] { "choi_rang", "park_gyuhyuk", "ha_young" });
            Assert.AreEqual(2, b.Allies[0].SpellPower);
            Assert.AreEqual(2, b.Allies[1].SpellPower, "박규혁 = 마법");
            Assert.AreEqual(0, b.Allies[2].SpellPower, "하영 = 물리");
        }

        [Test]
        public void 구원_아군이_쓰러지면_뱀_최대2번_전투끝나면_사라짐()
        {
            var db = Db();
            Fake(db, "gu_yeonghyeok", "구원", ClassRole.Attack, AttackKind.Magic, 12);
            var b = New(db, new[] { "park_gyuhyuk", "ha_young", "gu_yeonghyeok" });
            var park = b.Allies[0];
            b.DealDamage(E(b), park, 999, AttackRange.Melee, AttackKind.Physical);
            var snake = b.Allies.Single(a => a.IsSummon);
            Assert.AreEqual(park.Speed, snake.Speed);
            Assert.AreEqual(20, snake.Hp);
            b.DealDamage(E(b), b.Allies[1], 999, AttackRange.Melee, AttackKind.Physical);
            b.DealDamage(E(b), snake, 999, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(2, b.Allies.Count(a => a.IsSummon), "뱀이 쓰러져도 새 뱀은 안 나옴, 최대 2");
            Assert.AreEqual(BattleState.Running, b.State);

            // 뱀 차례: 맨 앞 적에게 5
            int hp = E(b).Hp;
            for (int i = 0; i < 20 && b.State == BattleState.Running && E(b).Hp == hp; i++) b.EndTurn(b.CurrentActor.UnitId);
            Assert.AreEqual(hp - 5, E(b).Hp);
        }

        // ---------- 콤보 ----------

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
            var b = New(db, new[] { "ha_young" });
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
