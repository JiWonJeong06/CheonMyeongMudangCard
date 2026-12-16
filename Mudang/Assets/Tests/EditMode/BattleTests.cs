using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mudang.Core.Battle;
using Mudang.Core.Data;
using NUnit.Framework;
using UnityEngine;

namespace Mudang.Tests
{
    /// <summary>2단계 전투 계산부 테스트. 화면 없이 규칙만 확인한다.</summary>
    public class BattleTests
    {
        // ---------- 준비 도우미 ----------

        static GameDatabase RealDb()
        {
            string dir = Path.Combine(Application.dataPath, "Resources", "Data");
            string Read(string name) => File.ReadAllText(Path.Combine(dir, name + ".csv"));
            var r = GameDataLoader.Load(Read);
            Assert.IsTrue(r.Ok, string.Join("\n", r.Errors));
            return r.Database;
        }

        static GameDatabase Db()
        {
            var db = RealDb();
            // 시험용 적: 저항 0 / 저항 25%, 속도 1 (항상 마지막에 움직임)
            db.Enemies["dummy"] = new EnemyDef { Id = "dummy", Name = "허수아비", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            db.Enemies["dummy2"] = new EnemyDef { Id = "dummy2", Name = "허수아비2", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 1, Row = EnemyRow.Back, Resist = new Resistances(0, 0, 0, 0) };
            db.Enemies["tough"] = new EnemyDef { Id = "tough", Name = "단단이", Tier = EnemyTier.Elite, MaxHp = 200, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(25, 25, 25, 25) };
            db.Enemies["weak"] = new EnemyDef { Id = "weak", Name = "약골", Tier = EnemyTier.Normal, MaxHp = 5, Speed = 1, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            db.Enemies["fast"] = new EnemyDef { Id = "fast", Name = "날쌘이", Tier = EnemyTier.Normal, MaxHp = 200, Speed = 50, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            return db;
        }

        static CardDef Card(GameDatabase db, string id, CardType type, CardTarget target, int cost, string script, int? n = null, int? m = null, bool exhaust = false)
        {
            var errors = new List<string>();
            var c = new CardDef
            {
                Id = id, Name = id, Owner = "테스트", Type = type, Target = target, Cost = cost, N = n, M = m, Exhaust = exhaust,
                EffectScriptText = script, Effects = EffectScript.Parse(script, n, m, errors, id),
            };
            Assert.IsEmpty(errors, string.Join("\n", errors));
            db.Cards[id] = c;
            return c;
        }

        static AllySetup Ally(GameDatabase db, string characterId, int slot, int? hp = null, int deckSize = 20) => new AllySetup
        {
            CharacterId = characterId, Slot = slot, Hp = hp ?? db.Characters[characterId].MaxHp,
            DeckCardIds = Enumerable.Repeat("pg1", deckSize).ToList(), // 덱 내용은 테스트마다 손패를 직접 넣어서 씀
        };

        /// <summary>현재 차례인 아군 손패에 시험 카드를 넣고 그 카드를 돌려준다.</summary>
        static CardInstance Give(Battle b, CardDef def, int id)
        {
            var ally = (AllyUnit)b.CurrentActor;
            var c = new CardInstance(10000 + id, def);
            ally.Hand.Add(c);
            return c;
        }

        static AllyUnit Cur(Battle b) => (AllyUnit)b.CurrentActor;

        /// <summary>시험용 전투. 적은 기본으로 아무 피해도 주지 않음 (attack: true면 기본 행동: 행동 데이터가 없는 시험용 적은 선두에게 5 + 최대 체력/10).</summary>
        static Battle New(GameDatabase db, AllySetup[] allies, string[] enemies, bool attack = false)
        {
            var b = new Battle(db, allies, enemies, 1);
            if (!attack) b.EnemyBrain = e => EnemyIntent.Attack("가만히", EnemyTarget.Front, 0);
            return b;
        }

        // ---------- 차례 · 에너지 · 덱 ----------

        [Test]
        public void 연출_사건_카드는_행동_다음_피해와_좋은효과()
        {
            var db = Db();
            var hit = Card(db, "hit", CardType.Attack, CardTarget.Front, 0, "dmg:N ; block_self:M", 7, 3);
            var b = New(db, new[] { Ally(db, "ha_young", 0) }, new[] { "dummy" });
            b.Start();
            var a = Cur(b);
            int from = b.Events.Count;
            b.PlayCard(a.UnitId, Give(b, hit, 1).InstanceId);
            var ev = b.Events.Skip(from).ToList();
            Assert.AreEqual(BattleEventType.Act, ev[0].Kind);
            Assert.IsTrue(ev[0].Attack);
            Assert.AreEqual((int)AttackRange.Melee, ev[0].Range);
            var h = ev.First(e => e.Kind == BattleEventType.Hit);
            Assert.AreEqual(a.UnitId, h.Actor);
            Assert.AreEqual(7, h.Amount);
            Assert.AreEqual(193, h.HpAfter);
            Assert.IsTrue(ev.Any(e => e.Kind == BattleEventType.Buff && e.Text == "block" && e.Amount == 3 && e.Target == a.UnitId));
            Assert.IsTrue(ev.Zip(ev.Skip(1), (x, y) => y.Seq == x.Seq + 1).All(ok => ok), "번호가 1씩 늘어남");

            // 멀티: 판 모습으로 옮겨도 같은 사건 · 같은 전투 번호
            var mirror = Battle.FromSnapshot(db, b.Snapshot());
            Assert.AreEqual(b.Nonce, mirror.Nonce);
            Assert.AreEqual(b.Events.Last().Seq, mirror.Events.Last().Seq);
        }

        [Test]
        public void 행동순서_속도순_같으면_아군먼저()
        {
            var db = Db();
            db.Enemies["same"] = new EnemyDef { Id = "same", Name = "같은속도", MaxHp = 50, Speed = 12, Row = EnemyRow.Front, Resist = new Resistances(0, 0, 0, 0) };
            // 하영 속도 12 (공격), 신지현 10 (수호), 심여레 8 (지원) — 2026-12-14 직업군 속도
            var b = New(db, new[] { Ally(db, "shin_jihyun", 0), Ally(db, "ha_young", 1), Ally(db, "sim_yeore", 2) }, new[] { "same" });
            b.Start();
            var names = b.TurnOrder.Select(u => u.Name).ToList();
            CollectionAssert.AreEqual(new[] { "하영", "같은속도", "신지현", "심여레" }, names);
            Assert.AreEqual("하영", b.CurrentActor.Name);
        }

        [Test]
        public void 에너지_턴마다_3_최대10_남으면_넘어감()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "ha_young", 0) }, new[] { "dummy" });
            b.Start();
            Assert.AreEqual(3, Cur(b).Energy);
            for (int i = 0; i < 4; i++) b.EndTurn(Cur(b).UnitId);
            Assert.AreEqual(10, Cur(b).Energy); // 3 → 6 → 9 → 10(최대) → 10
        }

        [Test]
        public void 손패5장_턴끝에_버림_다떨어지면_다시섞음()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "ha_young", 0, deckSize: 7) }, new[] { "dummy" });
            b.Start();
            var a = Cur(b);
            Assert.AreEqual(5, a.Hand.Count);
            Assert.AreEqual(2, a.DrawPile.Count);
            b.EndTurn(a.UnitId);
            // 남은 2장 + 버린 5장을 섞어 3장 → 손패 5장
            Assert.AreEqual(5, a.Hand.Count);
            Assert.AreEqual(7, a.Hand.Count + a.DrawPile.Count + a.DiscardPile.Count);
        }

        [Test]
        public void 명령_검사_차례아님_에너지부족_대상없음()
        {
            var db = Db();
            var big = Card(db, "big", CardType.Attack, CardTarget.Chosen, 5, "dmg:N", 10);
            var b = New(db, new[] { Ally(db, "ha_young", 0), Ally(db, "sim_yeore", 1) }, new[] { "dummy" });
            b.Start();
            var c = Give(b, big, 1);
            Assert.IsNotNull(b.PlayCard(b.Allies[1].UnitId, c.InstanceId, b.Enemies[0].UnitId)); // 심여레 차례 아님
            Assert.IsNotNull(b.PlayCard(Cur(b).UnitId, c.InstanceId, b.Enemies[0].UnitId));     // 에너지 3 < 5
            var small = Give(b, Card(db, "small", CardType.Attack, CardTarget.Chosen, 1, "dmg:N", 1), 2);
            Assert.IsNotNull(b.PlayCard(Cur(b).UnitId, small.InstanceId));                       // 대상 없음
            Assert.IsNull(b.PlayCard(Cur(b).UnitId, small.InstanceId, b.Enemies[0].UnitId));
        }

        // ---------- 방어도 · 보호막 · 피해 ----------

        [Test]
        public void 방어도는_다음바퀴에_사라지고_보호막이_방어도로_바뀜()
        {
            var db = Db();
            var guard = Card(db, "guard", CardType.Skill, CardTarget.Self, 0, "block_self:N ; shield_self:M", 4, 10);
            var b = New(db, new[] { Ally(db, "ha_young", 0) }, new[] { "dummy" });
            b.Start();
            var a = Cur(b);
            b.PlayCard(a.UnitId, Give(b, guard, 1).InstanceId);
            Assert.AreEqual(4, a.Block);
            Assert.AreEqual(10, a.Shield);
            b.EndTurn(a.UnitId); // 허수아비가 때림 (방어도 4가 먼저 막음, 보호막은 안 막음)
            Assert.AreEqual(10, a.Block, "방어도 4는 사라지고 보호막 10이 방어도 10이 됨 (더해지지 않음)");
            Assert.AreEqual(0, a.Shield);
        }

        [Test]
        public void 보호막은_내차례가_아니라_한바퀴가_끝나야_방어도로()
        {
            // 2026-12-14 정지원: 보호막 · 방어도는 「한 바퀴」 기준
            var db = Db();
            var guard = Card(db, "guard", CardType.Skill, CardTarget.Self, 0, "shield_self:N", 10);
            var b = New(db, new[] { Ally(db, "ha_young", 0), Ally(db, "sim_yeore", 1) }, new[] { "dummy" });
            b.Start();
            var ha = Cur(b);
            Assert.AreEqual("하영", ha.Name);
            b.PlayCard(ha.UnitId, Give(b, guard, 1).InstanceId);
            b.EndTurn(ha.UnitId);
            while (b.State == BattleState.Running && Cur(b).Name != "심여레") b.EndTurn(Cur(b).UnitId);
            Assert.AreEqual(1, b.Round, "아직 같은 바퀴");
            Assert.AreEqual(10, ha.Shield, "같은 바퀴 안에서는 보호막 그대로");
            b.EndTurn(Cur(b).UnitId);
            Assert.AreEqual(2, b.Round);
            Assert.AreEqual(10, ha.Block, "새 바퀴가 시작되면 방어도로");
            Assert.AreEqual(0, ha.Shield);
        }

        [Test]
        public void 피해_방어도먼저_남은피해에_저항_반올림()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "im_hoon", 0) }, new[] { "tough" });
            b.Start();
            var e = b.Enemies[0];
            var a = Cur(b);
            e.Block = 3;
            var r = b.DealDamage(a, e, 10, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(3, r.Blocked);
            Assert.AreEqual(5, r.HpLost, "남은 7 × 75% = 5.25 → 5");
            r = b.DealDamage(a, e, 6, AttackRange.Melee, AttackKind.Physical);
            Assert.AreEqual(5, r.HpLost, "6 × 75% = 4.5 → 반올림 5");
        }

        [Test]
        public void 여러번때리기_공격력은_매번더함()
        {
            var db = Db();
            var multi = Card(db, "multi", CardType.Attack, CardTarget.Front, 0, "dmg:N:3", 2);
            var b = New(db, new[] { Ally(db, "im_hoon", 0) }, new[] { "dummy" });
            b.Start();
            var a = Cur(b);
            a.AttackPower = 3;
            b.PlayCard(a.UnitId, Give(b, multi, 1).InstanceId);
            Assert.AreEqual(200 - 3 * (2 + 3), b.Enemies[0].Hp);
        }

        [Test]
        public void 칼바람_3번째_공격카드면_2배()
        {
            var db = Db();
            var poke = Card(db, "poke", CardType.Attack, CardTarget.Front, 0, "dmg:N", 1);
            var b = New(db, new[] { Ally(db, "ha_young", 0) }, new[] { "dummy" });
            b.Start();
            var a = Cur(b);
            b.PlayCard(a.UnitId, Give(b, poke, 1).InstanceId);
            b.PlayCard(a.UnitId, Give(b, poke, 2).InstanceId);
            int before = b.Enemies[0].Hp;
            b.PlayCard(a.UnitId, Give(b, db.Cards["hy1"], 3).InstanceId); // 칼바람 N=6
            Assert.AreEqual(12, before - b.Enemies[0].Hp);
        }

        [Test]
        public void 버티기_체력절반이하면_방어도2배()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "park_gyuhyuk", 0, hp: 40) }, new[] { "dummy" });
            b.Start();
            b.PlayCard(Cur(b).UnitId, Give(b, db.Cards["pg3"], 1).InstanceId); // N=6
            Assert.AreEqual(12, Cur(b).Block);
        }

        [Test]
        public void 보호막나누기_똑같이_나머지는_체력낮은아군()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "shin_jihyun", 0), Ally(db, "ha_young", 1, hp: 30), Ally(db, "sim_yeore", 2) }, new[] { "dummy" });
            b.Start();
            var shin = b.Allies[0];
            // 하영(속도 12)이 먼저 → 차례 넘기고, 심여레(9) 넘기고, 신지현(8) 차례
            b.EndTurn(b.Allies[1].UnitId);
            b.EndTurn(b.Allies[2].UnitId);
            Assert.AreEqual(shin, b.CurrentActor);
            shin.Shield = 11;
            b.PlayCard(shin.UnitId, Give(b, db.Cards["sj3"], 1).InstanceId);
            Assert.AreEqual(0, shin.Shield);
            Assert.AreEqual(6, b.Allies[1].Block, "5 + 나머지 1 (체력 낮은 하영)");
            Assert.AreEqual(5, b.Allies[2].Block);
        }

        // ---------- 쓰러짐 · 부활 · 승패 ----------

        [Test]
        public void 산신의숨_쓰러진아군_30퍼센트로_부활()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "sim_yeore", 0), Ally(db, "ha_young", 1, hp: 0) }, new[] { "dummy" });
            b.Start();
            var ha = b.Allies[1];
            Assert.IsTrue(ha.Downed);
            var card = Give(b, db.Cards["sy6"], 1);
            Assert.IsNotNull(b.PlayCard(Cur(b).UnitId, card.InstanceId, Cur(b).UnitId), "살아 있는 아군은 고를 수 없음");
            Assert.IsNull(b.PlayCard(Cur(b).UnitId, card.InstanceId, ha.UnitId));
            Assert.IsFalse(ha.Downed);
            Assert.AreEqual(20, ha.Hp); // 65 × 30% = 19.5 → 20
            Assert.Contains(card, Cur(b).ExhaustPile, "소멸");
        }

        [Test]
        public void 승리하면_쓰러진아군_30퍼센트로_부활_성적S()
        {
            var db = Db();
            var kill = Card(db, "kill", CardType.Attack, CardTarget.Front, 0, "dmg:N", 50);
            var b = New(db, new[] { Ally(db, "im_hoon", 0), Ally(db, "ha_young", 1, hp: 0) }, new[] { "weak" });
            b.Start();
            b.PlayCard(Cur(b).UnitId, Give(b, kill, 1).InstanceId);
            Assert.AreEqual(BattleState.Won, b.State);
            Assert.AreEqual("S", b.Grade);
            Assert.AreEqual(20, b.Allies[1].Hp);
        }

        [Test]
        public void 적_임시행동은_선두를_때림_전멸하면_패배()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "ha_young", 0, hp: 1), Ally(db, "sim_yeore", 1, hp: 1) }, new[] { "fast" }, attack: true);
            b.Start(); // 날쌘이(속도 50)가 먼저 하영(선두)을 때림
            Assert.IsTrue(b.Allies[0].Downed);
            Assert.IsFalse(b.Allies[1].Downed);
            b.EndTurn(Cur(b).UnitId);
            Assert.AreEqual(BattleState.Lost, b.State);
            Assert.AreEqual("F", b.Grade);
        }

        [Test]
        public void 대신맞기_반격()
        {
            var db = Db();
            var b = New(db, new[] { Ally(db, "ha_young", 0), Ally(db, "shin_jihyun", 1) }, new[] { "dummy" }, attack: true);
            b.Start(); // 하영(12) → 신지현(8) → 허수아비(1)
            b.EndTurn(b.Allies[0].UnitId);
            var shin = b.Allies[1];
            b.PlayCard(shin.UnitId, Give(b, db.Cards["tk6"], 1).InstanceId, b.Allies[0].UnitId); // 대신 맞기 → 하영
            b.PlayCard(shin.UnitId, Give(b, db.Cards["tk3"], 2).InstanceId);                       // 반격 N=3
            b.EndTurn(shin.UnitId);
            Assert.AreEqual(65, b.Allies[0].Hp, "하영 대신 신지현이 맞음");
            Assert.Less(shin.Hp, 80);
            Assert.AreEqual(200 - 3, b.Enemies[0].Hp, "반격 3");
        }

        // ---------- 실제 카드 전부 돌려 보기 ----------

        [Test]
        public void 실제카드_80장으로_무작위_전투_끝까지()
        {
            var db = RealDb();
            var allCards = db.Cards.Keys.ToList();
            var parties = new[]
            {
                new[] { "park_gyuhyuk", "ha_young", "sim_yeore" },
                new[] { "shin_jihyun", "im_hoon", "lee_ara" },
                new[] { "han_juwon", "choi_hwanjo", "sim_yeore" },
                new[] { "sodam", "gu_yeonghyeok", "lee_ara" },   // 2026-12-16 소담희 · 구원
                new[] { "baek_jinman", "choi_rang", "an_donggi" }, // 2026-12-16 백진만 · 최랑 · 안동기
            };
            int finished = 0;
            for (int seed = 1; seed <= 30; seed++)
            {
                var party = parties[seed % parties.Length];
                var setups = party.Select((id, i) => new AllySetup
                {
                    CharacterId = id, Slot = i, Hp = db.Characters[id].MaxHp, DeckCardIds = allCards,
                }).ToList();
                var enemies = new[] { "mongdalgwi", "mulgwisin", "songaksi", "dokkaebibul" };
                var b = new Battle(db, setups, enemies, seed);
                b.Start();
                var rng = new System.Random(seed);

                for (int step = 0; step < 3000 && b.State == BattleState.Running; step++)
                {
                    var a = Cur(b);
                    if (b.PendingDiscard > 0)
                    {
                        Assert.IsNull(b.Discard(a.UnitId, a.Hand.Take(b.PendingDiscard).Select(c => c.InstanceId).ToList()));
                        continue;
                    }
                    var playable = a.Hand.Where(c => b.CantPlay(a, c) == null).ToList();
                    if (playable.Count == 0 || rng.Next(6) == 0) { Assert.IsNull(b.EndTurn(a.UnitId)); continue; }
                    var card = playable[rng.Next(playable.Count)];
                    int? target = card.Def.Target switch
                    {
                        CardTarget.Chosen => b.LivingEnemies()[0].UnitId,
                        CardTarget.ChosenAlly => b.Allies.First(x => x.Alive).UnitId,
                        CardTarget.DownedAlly => b.Allies.FirstOrDefault(x => x.Downed)?.UnitId,
                        _ => null,
                    };
                    if (card.Def.Target == CardTarget.DownedAlly && target == null) { a.Hand.Remove(card); a.DiscardPile.Add(card); continue; }
                    Assert.IsNull(b.PlayCard(a.UnitId, card.InstanceId, target), card.Def.Name);
                }
                Assert.AreNotEqual(BattleState.Running, b.State, $"seed {seed}: 3000번 안에 안 끝남");
                finished++;
            }
            Assert.AreEqual(30, finished);
        }
    }
}
