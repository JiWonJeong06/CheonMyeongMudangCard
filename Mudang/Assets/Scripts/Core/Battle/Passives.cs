using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 캐릭터 패시브 (skills.csv 「값」, 18_밸런스_개편안 §4, 2026-12-18 정지원 확정).
    /// 값은 영력 단계(0 · 1 · 2) 줄을 그대로 쓴다 (더하지 않음).
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>수호 캐릭터가 방어도로 막은 피해 합계 (해금 퀘스트: 백진만).</summary>
        public int GuardianBlocked { get; private set; }
        /// <summary>이번 전투에서 한 번이라도 쓰러진 아군 캐릭터 (영력 「안 쓰러지고 장 클리어」).</summary>
        public readonly HashSet<string> EverDowned = new HashSet<string>();

        static bool Is(AllyUnit a, string id) => a != null && a.Def.Id == id && a.Passive != null && !a.IsSummon;
        AllyUnit Holder(string id) => Allies.FirstOrDefault(a => Is(a, id) && a.Alive);

        static int Count(AllyUnit a, string key) => a.PassiveCount.TryGetValue(key, out var n) ? n : 0;
        static void Bump(AllyUnit a, string key) => a.PassiveCount[key] = Count(a, key) + 1;

        void NoteBlocked(Unit target, int blocked)
        {
            if (blocked > 0 && target is AllyUnit a && !a.IsSummon && a.Def.Role == ClassRole.Guardian) GuardianBlocked += blocked;
        }

        // ================= 전투 시작 =================

        /// <summary>첫 바퀴가 시작되기 전: 저항 · 마법력 · 속도 · 첫 공격.</summary>
        void PassivesBeforeFirstRound()
        {
            // 신지현 「지킨다는 약속」: 아군 전체 물리 · 마법 저항 +%, (2단계) 전투 시작 때 아군 전체 보호막
            var shin = Holder("shin_jihyun");
            if (shin != null)
                foreach (var a in Allies.Where(x => x.Alive))
                {
                    ApplyFx(a, Fx.PhysResistUp, shin.Passive.P("resist"));
                    ApplyFx(a, Fx.MagicResistUp, shin.Passive.P("resist"));
                    GainShield(a, shin.Passive.P("shield"));
                }

            // 최랑 「마법방울」: 마법 아군 전체 마법력 + (전투 내내)
            var rang = Holder("choi_rang");
            if (rang != null)
                foreach (var a in Allies.Where(x => x.Alive && x.Kind == AttackKind.Magic)) a.SpellPower += rang.Passive.P("spell");

            // 임훈 「돌격」: 첫 바퀴 속도 +, 첫 공격 카드 피해 +, (2단계) 첫 차례 에너지 +1
            var im = Holder("im_hoon");
            if (im != null)
            {
                ApplyFx(im, Fx.SpeedUp, im.Passive.P("speed"), 1);
                im.FirstTurnAttackUp += im.Passive.P("dmg");
                im.PendingEnergy += im.Passive.P("energy");
            }
        }

        /// <summary>첫 바퀴가 시작된 뒤: 바퀴마다 줄어드는 효과 (첫 바퀴부터 셈).</summary>
        void PassivesAfterFirstRound()
        {
            // 최랑 2단계: 적 전체 마법 취약
            var rang = Holder("choi_rang");
            if (rang != null && rang.Passive.P("vuln") > 0)
                foreach (var e in LivingEnemies()) ApplyFx(e, Fx.MagicVuln, rang.Passive.P("vuln"), 0, rang);
        }

        // ================= 바퀴 시작 =================

        void PassivesAtRoundStart()
        {
            if (Round == 0) return;
            foreach (var a in Allies) a.PassiveCount.Remove("round");

            // 심여레 「밥심」: 매 바퀴 체력이 가장 낮은 아군 회복, (2단계) 재생
            var sim = Holder("sim_yeore");
            if (sim != null)
            {
                var low = Allies.Where(x => x.Alive).OrderBy(x => x.Hp).ThenBy(x => x.Slot).FirstOrDefault();
                if (low != null)
                {
                    Heal(low, sim.Passive.P("heal"));
                    ApplyFx(low, Fx.Regen, sim.Passive.P("regen"), 0, sim);
                }
            }

            // 이아라 「칠성점괘」: 홀수 바퀴(2단계: 매 바퀴). 길(70%) 아군 전체 축복 / 흉(30%) 적 전체 약화. 길운이면 두 번 굴려 길이 나오면 길
            var ara = Holder("lee_ara");
            if (ara != null && OnBeat(ara.Passive))
            {
                var p = ara.Passive;
                bool good = Rng.Next(100) < p.P("good", 70);
                if (!good && UseLuck(ara)) good = Rng.Next(100) < p.P("good", 70);
                if (good)
                {
                    Log.Add(L.F("{0}: 점괘 — 길 (아군 전체 축복 {1})", ara.Name, p.P("bless")));
                    foreach (var a in Allies.Where(x => x.Alive)) ApplyFx(a, Fx.Bless, p.P("bless"), 0, ara);
                }
                else
                {
                    Log.Add(L.F("{0}: 점괘 — 흉 (적 전체 약화 {1})", ara.Name, p.P("weak")));
                    foreach (var e in LivingEnemies()) ApplyFx(e, Fx.Weak, p.P("weak"), 0, ara);
                }
            }

            // 안동기 「오방기 기운」: 짝수 바퀴, 무작위 아군 N명 다음 차례 에너지 +1, (1단계) 그 아군 회복
            var dong = Holder("an_donggi");
            if (dong != null && OnBeat(dong.Passive))
            {
                var p = dong.Passive;
                var pool = Allies.Where(x => x.Alive && !x.IsSummon).ToList();
                Rng.Shuffle(pool);
                foreach (var a in pool.Take(Math.Max(1, p.P("count", 1))))
                {
                    a.PendingEnergy += p.P("energy", 1);
                    EmitBuff(a, "energy", p.P("energy", 1));
                    Log.Add(L.F("{0}: 오방기 기운 → {1} 다음 차례 에너지 +{2}", dong.Name, a.Name, p.P("energy", 1)));
                    Heal(a, p.P("heal"));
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
            if (!(source is AllyUnit a) || target.IsAlly) return raw;

            // 최환조 「명사수」: 후방 적을 때리면 피해 +
            if (Is(a, "choi_hwanjo"))
            {
                var alive = LivingEnemies();
                if (alive.Count > 0 && alive[alive.Count - 1] == target)
                {
                    raw += a.Passive.P("dmg");
                    Log.Add(L.F("  {0}: 「명사수」 +{1}", a.Name, a.Passive.P("dmg")));
                }
            }

            // 구원 「뱀독」: 독에 걸린 적을 때리면 피해 +
            if (Is(a, "gu_yeonghyeok") && target.Has(Fx.Poison))
            {
                raw += a.Passive.P("dmg");
                Log.Add(L.F("  {0}: 「뱀독」 +{1}", a.Name, a.Passive.P("dmg")));
            }
            return raw;
        }

        /// <summary>공격으로 한 번 맞은 뒤 (반격 피해는 빼고). blockBefore = 맞기 전 방어도.</summary>
        void AfterHitPassives(Unit source, Unit target, int blockBefore, AttackKind kind)
        {
            // 공격한 쪽: 소담희 · 최환조 · 구원
            if (source is AllyUnit a && !target.IsAlly && target.Alive)
            {
                // 소담희 「사자의 낫」: 표식이 있는 적을 때리면 방어도 (한 바퀴 N번). 표식은 이 피해에 쓰여 줄어들었을 수 있으니 맞기 전 기준
                if (Is(a, "sodam") && markedBeforeHit && Count(a, "round") < a.Passive.P("times", 2))
                {
                    Bump(a, "round");
                    a.Block += a.Passive.P("block");
                    EmitBuff(a, "block", a.Passive.P("block"));
                }
                if (Is(a, "choi_hwanjo") && a.Passive.P("mark") > 0)
                {
                    var alive = LivingEnemies();
                    if (alive.Count > 0 && alive[alive.Count - 1] == target) ApplyFx(target, Fx.Mark, a.Passive.P("mark"), 0, a);
                }
                if (Is(a, "gu_yeonghyeok") && a.Passive.P("poison") > 0 && target.Has(Fx.Poison))
                    ApplyFx(target, Fx.Poison, a.Passive.P("poison"), 0, a);
            }

            // 맞은 쪽: 백진만 「되비춤」 — 방어도가 남아 있을 때 맞으면 반격, (2단계) 때린 적에게 표식
            if (target is AllyUnit b && Is(b, "baek_jinman") && b.Alive && blockBefore > 0 && source.Alive)
            {
                Log.Add(L.F("  {0}: 「되비춤」", b.Name));
                DealDamage(b, source, b.Passive.P("counter"), b.Range, b.Kind, isAttack: false);
                if (source.Alive && b.Passive.P("mark") > 0) ApplyFx(source, Fx.Mark, b.Passive.P("mark"), 0, b);
            }
        }

        /// <summary>DealDamage가 표식을 쓰기 전에 표식이 있었는지 (소담희 패시브).</summary>
        bool markedBeforeHit;

        /// <summary>한 번 맞은 뒤.</summary>
        void OnHit(Unit source, Unit target, DamageResult r) => CheckLowHp(target);

        /// <summary>체력이 줄었을 때: 박규혁 「다시는 잃지 않는다」 — 아군 체력이 30% 아래로 내려가면 그 아군에게 방어도 (아군마다 전투 1번).</summary>
        void CheckLowHp(Unit u)
        {
            if (!(u is AllyUnit a) || a.Downed) return;
            var park = Holder("park_gyuhyuk");
            if (park == null) return;
            var p = park.Passive;
            string key = "saved_" + a.UnitId;
            if (Count(park, key) > 0 || a.Hp * 100 >= a.MaxHp * p.P("hp", 30)) return;
            Bump(park, key);
            a.Block += p.P("block");
            EmitBuff(a, "block", p.P("block"));
            GainShield(a, p.P("shield"));
            Log.Add(L.F("  {0}: 「다시는 잃지 않는다」 → {1} 방어도 +{2}", park.Name, a.Name, p.P("block")));
        }

        /// <summary>누가 쓰러졌을 때: 명부 (소담희 전용 효과).</summary>
        void OnUnitDowned(Unit u)
        {
            if (u is AllyUnit downed && !downed.IsSummon) EverDowned.Add(downed.Def.Id);
            if (!u.IsAlly && u.Has(Fx.Ledger))
            {
                int v = u.Get(Fx.Ledger);
                Log.Add(L.F("  {0}: 명부 — 아군 전체 방어도 +{1}", u.Name, v));
                foreach (var a in Allies.Where(x => x.Alive)) { a.Block += v; EmitBuff(a, "block", v); }
            }
        }

        /// <summary>회복을 받았을 때.</summary>
        void OnHealed(Unit u, int amount) { }

        /// <summary>콤보에 성공했을 때: 흐름 +1, 하영 「완벽주의」 (한 차례에 1번).</summary>
        void OnCombo(AllyUnit a)
        {
            if (a.Has(Fx.Flow)) a.FxVal[(int)Fx.Flow]++;
            if (!Is(a, "ha_young") || Count(a, "combo") >= a.Passive.P("times", 1)) return;
            Bump(a, "combo");
            var p = a.Passive;
            a.Energy = Math.Min(a.Def.EnergyMax, a.Energy + p.P("energy"));
            if (p.P("power") > 0) { a.AddTempPower(a.Kind, p.P("power")); EmitBuff(a, "attack", p.P("power")); }
            if (p.P("draw") > 0) Draw(a, p.P("draw"));
            Log.Add(L.F("  {0}: 「완벽주의」 에너지 +{1}, 공격력 +{2}", a.Name, p.P("energy"), p.P("power")));
        }

        // ================= 소환 (지금은 없음: 판 모습 호환용) =================

        static CharacterDef SummonDef(int speed) => new CharacterDef
        {
            Id = "summon", Name = L.T("소환"), Role = ClassRole.Attack, Kind = AttackKind.Magic, Range = AttackRange.Melee,
            MaxHp = 1, Speed = speed, EnergyPerTurn = 0, EnergyMax = 0, HandSize = 0, Resist = new Resistances(0, 0),
        };
    }
}
