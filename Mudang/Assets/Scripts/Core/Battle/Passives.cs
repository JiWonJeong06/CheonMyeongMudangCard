using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 캐릭터 패시브 (skills.csv 「값」, 14_원본 + 16번 요약 3, 2026-12-16).
    /// 값은 신내림 단계 줄을 그대로 쓴다 (더하지 않음). 원본에 없는 부분은 skills.csv 메모와 결정_기록 「물어볼 것」에 적음.
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>최랑 신내림 2단계: 적 마법 저항 -%.</summary>
        int enemyMagicResistDown;

        /// <summary>소담희 「사자와 계약」으로 지정한 적 (UnitId).</summary>
        readonly HashSet<int> sodamMarked = new HashSet<int>();

        /// <summary>구원 「뱀의 계약」으로 부른 뱀 수.</summary>
        int snakesSummoned;

        static bool Is(AllyUnit a, string id) => a != null && a.Def.Id == id && a.Passive != null && !a.IsSummon;
        AllyUnit Holder(string id) => Allies.FirstOrDefault(a => Is(a, id) && a.Alive);

        static int Count(AllyUnit a, string key) => a.PassiveCount.TryGetValue(key, out var n) ? n : 0;
        static void Bump(AllyUnit a, string key) => a.PassiveCount[key] = Count(a, key) + 1;

        // ================= 전투 시작 =================

        /// <summary>첫 바퀴가 시작되기 전: 보호막 · 공격력/마법력 · 저항.</summary>
        void PassivesBeforeFirstRound()
        {
            // 신지현 「월도의 저항」: 아군 전체 저항 +%, (신내림 2) 방어도 — 보호막으로 주면 첫 바퀴에 방어도가 됨
            var shin = Holder("shin_jihyun");
            if (shin != null)
                foreach (var a in Allies.Where(x => x.Alive))
                {
                    ApplyFx(a, Fx.ResistUp, shin.Passive.P("resist"));
                    a.Shield += shin.Passive.P("shield");
                }

            // 최랑 「마법방울」: 마법 아군 전체 마법력 +, (신내림 2) 적 마법 저항 -
            var rang = Holder("choi_rang");
            if (rang != null)
            {
                foreach (var a in Allies.Where(x => x.Alive && x.Kind == AttackKind.Magic)) a.SpellPower += rang.Passive.P("spell");
                enemyMagicResistDown = rang.Passive.P("enemy_magic_resist");
            }

            // 소담희 「사자와 계약」: 적 1명(신내림 1부터 전체) 지정
            var sodam = Holder("sodam");
            if (sodam != null)
            {
                var alive = Enemies.Where(e => e.Alive).ToList();
                if (sodam.Passive.P("all") > 0) foreach (var e in alive) sodamMarked.Add(e.UnitId);
                else if (alive.Count > 0) sodamMarked.Add(Rng.Pick(alive).UnitId);
                Log.Add(L.F("{0}: 「사자와 계약」 지정 → ", sodam.Name) + string.Join(", ", Enemies.Where(e => sodamMarked.Contains(e.UnitId)).Select(e => e.Name)));
            }
        }

        /// <summary>첫 바퀴가 시작된 뒤: 바퀴 수가 있는 효과 (첫 바퀴부터 셈).</summary>
        void PassivesAfterFirstRound()
        {
            // 백진만 「거울의 반격」: N바퀴 동안 반격
            var baek = Holder("baek_jinman");
            if (baek != null) ApplyFx(baek, Fx.Reflect, baek.Passive.P("rounds"));
        }

        // ================= 바퀴 시작 =================

        void PassivesAtRoundStart()
        {
            if (Round == 0) return;

            // 심여레 「밥심」: 매 바퀴 아군 전체 회복
            var sim = Holder("sim_yeore");
            if (sim != null) foreach (var a in Allies.Where(x => x.Alive).ToList()) Heal(a, sim.Passive.P("heal"));

            // 이아라 「칠성점괘」: 홀수 바퀴(신내림 2: 매 바퀴). 길 50 · 흉 20 · 대길 25 · 대흉 5
            var ara = Holder("lee_ara");
            if (ara != null && OnBeat(ara.Passive))
            {
                int roll = Rng.Next(100);
                var p = ara.Passive;
                if (roll < 50)
                {
                    Log.Add(L.F("{0}: 점괘 — 길 (아군 재생 +{1})", ara.Name, p.P("good")));
                    foreach (var a in Allies.Where(x => x.Alive)) { a.Regen += p.P("good"); EmitBuff(a, "regen", p.P("good")); }
                }
                else if (roll < 70)
                {
                    Log.Add(L.F("{0}: 점괘 — 흉 (적 속도 -{1})", ara.Name, p.P("bad")));
                    foreach (var e in LivingEnemies()) ApplyFx(e, Fx.SpeedDown, p.P("bad"), 1, ara);
                }
                else if (roll < 95)
                {
                    Log.Add(L.F("{0}: 점괘 — 대길 (아군 회복 +{1})", ara.Name, p.P("great")));
                    foreach (var a in Allies.Where(x => x.Alive).ToList()) Heal(a, p.P("great"));
                }
                else
                {
                    Log.Add(L.F("{0}: 점괘 — 대흉 (적 속도 -{1})", ara.Name, p.P("worst")));
                    foreach (var e in LivingEnemies()) ApplyFx(e, Fx.SpeedDown, p.P("worst"), 1, ara);
                }
            }

            // 안동기 「오방기 기운」: 짝수 바퀴(신내림 2: 매 바퀴), 다섯 색 같은 확률, 아군 전체
            var dong = Holder("an_donggi");
            if (dong != null && OnBeat(dong.Passive))
            {
                var p = dong.Passive;
                var allies = Allies.Where(x => x.Alive && !x.IsSummon).ToList();
                switch (Rng.Next(5))
                {
                    case 0:
                        Log.Add(L.F("{0}: 오방기 — 빨강 (에너지 +{1})", dong.Name, p.P("energy")));
                        foreach (var a in allies) a.PendingEnergy += p.P("energy");
                        break;
                    case 1:
                        Log.Add(L.F("{0}: 오방기 — 파랑 (카드 {1}장 더)", dong.Name, p.P("draw")));
                        foreach (var a in allies) a.FirstTurnExtraDraw += p.P("draw");
                        break;
                    case 2:
                        Log.Add(L.F("{0}: 오방기 — 하양 (보호막 {1})", dong.Name, p.P("shield")));
                        foreach (var a in allies) { a.Shield += p.P("shield"); EmitBuff(a, "shield", p.P("shield")); }
                        break;
                    case 3:
                        Log.Add(L.F("{0}: 오방기 — 검정 (방어도 {1})", dong.Name, p.P("block")));
                        foreach (var a in allies) { a.Block += p.P("block"); EmitBuff(a, "block", p.P("block")); }
                        break;
                    default:
                        Log.Add(L.F("{0}: 오방기 — 노랑 (회복 {1})", dong.Name, p.P("heal")));
                        foreach (var a in allies) Heal(a, p.P("heal"));
                        break;
                }
            }
        }

        /// <summary>start 바퀴부터 every 바퀴마다.</summary>
        bool OnBeat(SkillDef p)
        {
            int start = Math.Max(1, p.P("start", 1)), every = Math.Max(1, p.P("every", 1));
            return Round >= start && (Round - start) % every == 0;
        }

        // ================= 차례 · 피해 · 회복 =================

        /// <summary>차례 시작 (독 · 재생 뒤): 「한 차례에 N번」 횟수를 새로.</summary>
        void OnTurnStart(Unit u)
        {
            if (u is AllyUnit a)
            {
                a.PassiveCount.Remove("turn");
                a.PassiveCount.Remove("combo");
            }
        }

        /// <summary>방어도로 막기 전에 피해를 바꾸는 패시브.</summary>
        int BeforeHit(Unit source, Unit target, int raw)
        {
            // 최환조 「명사수」: 거리(지나는 캐릭터 수, 대상 포함)만큼, 최대 +3 (신내림 1: +5). 한 차례에 1번 (신내림 2: 2번)
            if (source is AllyUnit hw && Is(hw, "choi_hwanjo") && !target.IsAlly && resolvingCard && CurrentActor == hw
                && Count(hw, "turn") < hw.Passive.P("times", 1))
            {
                int bonus = Math.Min(Distance(hw, target), hw.Passive.P("max", 3));
                if (bonus > 0)
                {
                    Bump(hw, "turn");
                    raw += bonus;
                    Log.Add(L.F("  {0}: 「명사수」 +{1}", hw.Name, bonus));
                }
            }

            // 소담희 「사자와 계약」 (원본 · 2026-12-16 정지원 「소담희 패시브 오류」): 지정한 적에게 맞으면 피해 -50%, 받은(줄어든) 피해만큼 보호막.
            // 한 차례에 1번. 신내림 1 = 적 전체 지정 · 2번, 신내림 2 = 보호막이 원래 받을 피해만큼 (full=1)
            if (target is AllyUnit sd && Is(sd, "sodam") && !source.IsAlly && sodamMarked.Contains(source.UnitId)
                && Count(sd, "turn") < sd.Passive.P("times", 1))
            {
                Bump(sd, "turn");
                int cut = Percent(raw, 100 - sd.Passive.P("cut", 50));
                int shield = sd.Passive.P("full") > 0 ? raw : cut;
                sd.Shield += shield;
                EmitBuff(sd, "shield", shield);
                Log.Add(L.F("  {0}: 「사자와 계약」 피해 {1} → {2}, 보호막 +{3}", sd.Name, raw, cut, shield));
                raw = cut;
            }
            return raw;
        }

        /// <summary>최환조 「명사수」 거리: 공격하는 캐릭터 앞의 아군 + 적 앞줄부터 대상까지 (대상 포함).</summary>
        public int Distance(AllyUnit from, Unit target)
        {
            int allies = Allies.Count(a => a.Alive && !a.IsSummon && a.Slot < from.Slot);
            var enemies = LivingEnemies();
            int at = enemies.IndexOf(target);
            return allies + (at < 0 ? 1 : at + 1);
        }

        /// <summary>한 번 맞은 뒤.</summary>
        void OnHit(Unit source, Unit target, DamageResult r) => CheckLowHp(target);

        /// <summary>체력이 줄었을 때: 박규혁 「리더의 힘」 · 임훈 「천연두의 저항」.</summary>
        void CheckLowHp(Unit u)
        {
            if (!(u is AllyUnit a) || a.Downed || a.Passive == null) return;
            var p = a.Passive;
            if (Is(a, "park_gyuhyuk") && Count(a, "battle") < p.P("times", 1) && a.Hp * 100 <= a.MaxHp * p.P("hp", 50))
            {
                Bump(a, "battle");
                a.Block += p.P("block");
                EmitBuff(a, "block", p.P("block"));
                ApplyFx(a, Fx.Fortify, p.P("fortify"));
                Log.Add(L.F("  {0}: 「리더의 힘」", a.Name));
            }
            if (Is(a, "im_hoon") && Count(a, "battle") < p.P("times", 2) && a.Hp * 100 <= a.MaxHp * p.P("hp", 30))
            {
                Bump(a, "battle");
                Log.Add(L.F("  {0}: 「천연두의 저항」", a.Name));
                Heal(a, p.P("heal"));
                a.NextCardCostDown = Math.Max(a.NextCardCostDown, p.P("cost"));
            }
        }

        /// <summary>반격 효과로 되받아친 뒤: 백진만 신내림 2 — 준 피해만큼 보호막.</summary>
        void AfterReflect(Unit reflector, DamageResult r)
        {
            if (reflector is AllyUnit b && Is(b, "baek_jinman") && b.Passive.P("shield_on_reflect") > 0)
            {
                int dealt = r.Blocked + r.HpLost;
                if (dealt > 0) { b.Shield += dealt; EmitBuff(b, "shield", dealt); }
            }
        }

        /// <summary>누가 쓰러졌을 때: 한주원 「배반자」 · 구원 「뱀의 계약」.</summary>
        void OnUnitDowned(Unit u)
        {
            if (!(u is AllyUnit down) || down.IsSummon) return;

            // 한주원 「배반자」: 혼자 살아남으면 공격 직업군 + 마법력 (전투마다 1번)
            var han = Holder("han_juwon");
            if (han != null && Count(han, "battle") == 0 && Allies.Count(a => a.Alive && !a.IsSummon) == 1)
            {
                Bump(han, "battle");
                han.RoleNow = ClassRole.Attack;
                han.SpellPower += han.Passive.P("spell");
                EmitBuff(han, "spell", han.Passive.P("spell"));
                Log.Add(L.F("  {0}: 「배반자」 — 공격 직업군, 마법력 +{1}", han.Name, han.Passive.P("spell")));
            }

            // 구원 「뱀의 계약」: 쓰러진 아군 자리에 뱀 (최대 2번, 신내림 1: 3번)
            var gu = Holder("gu_yeonghyeok");
            if (gu != null && snakesSummoned < gu.Passive.P("max", 2)) SummonSnake(down, gu.Passive.P("act_now") > 0);
        }

        /// <summary>회복을 받았을 때.</summary>
        void OnHealed(Unit u, int amount) { }

        /// <summary>콤보에 성공했을 때: 하영 「완벽주의」 (한 차례에 1번).</summary>
        void OnCombo(AllyUnit a)
        {
            if (!Is(a, "ha_young") || Count(a, "combo") >= a.Passive.P("times", 1)) return;
            Bump(a, "combo");
            var p = a.Passive;
            a.Energy = Math.Min(a.Def.EnergyMax, a.Energy + p.P("energy"));
            a.AttackPower += p.P("power");
            EmitBuff(a, "attack", p.P("power"));
            if (p.P("draw") > 0) Draw(a, p.P("draw"));
            Log.Add(L.F("  {0}: 「완벽주의」 에너지 +{1}, 공격력 +{2}", a.Name, p.P("energy"), p.P("power")));
        }

        // ================= 구원의 뱀 =================

        /// <summary>「임시」 뱀 (16번 요약 3): 체력 20 · 저항 0 · 마법 · 맨 앞 적에게 피해 5. 근거리로 둠 (원본에 없음).</summary>
        public const int SnakeHp = 20, SnakeDamage = 5;

        static CharacterDef SnakeDef(int speed) => new CharacterDef
        {
            Id = "snake", Name = L.T("뱀"), Role = ClassRole.Attack, Kind = AttackKind.Magic, Range = AttackRange.Melee,
            MaxHp = SnakeHp, Speed = speed, EnergyPerTurn = 0, EnergyMax = 0, HandSize = 0, Resist = new Resistances(0, 0, 0, 0),
        };

        void SummonSnake(AllyUnit fallen, bool actNow)
        {
            snakesSummoned++;
            var snake = new AllyUnit(nextUnitId++, SnakeDef(fallen.Speed), fallen.Slot, SnakeHp) { IsSummon = true };
            Allies.Add(snake);
            if (actNow) turnOrder.Insert(Math.Min(turnOrder.Count, turnIndex + 1), snake);
            Log.Add(L.F("  {0} 자리에 뱀이 나타남 (속도 {1})", fallen.Name, snake.Speed));
            EmitRevive(snake);
        }

        /// <summary>뱀 차례: 덱 없이 맨 앞 적에게 마법 피해.</summary>
        void SnakeAct(AllyUnit snake)
        {
            var alive = LivingEnemies();
            if (alive.Count == 0) return;
            EmitAct(snake, L.T("뱀"), true, snake.Range, alive[0]);
            DealDamage(snake, alive[0], SnakeDamage + snake.SpellPower, snake.Range, snake.Kind);
            CheckBattleEnd();
        }
    }
}
