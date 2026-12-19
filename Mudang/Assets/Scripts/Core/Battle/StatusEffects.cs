using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 버프 · 상태이상 처리 (15_효과_정리.md 2026-12-18 개편 + 전용 효과 13개, 수치 임시). 지속 단위는 바퀴:
    /// 새 바퀴가 시작될 때(BeginRound) 바퀴 효과 · 바퀴마다 줄어드는 효과가 1씩, 약화 · 취약 · 회복 감소가 2씩 줄어든다.
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>
        /// 효과 걸기. 나쁜 효과는 거울(되돌림) → 이겨 낸 몸(막음) → 상태이상 저항(종류마다 %) 순으로 막힌다. 걸렸으면 true.
        /// value: 중첩 · 바퀴 · 크기 (종류마다), rounds: Valued 종류의 기간 (0 = 전투 내내).
        /// </summary>
        public bool ApplyFx(Unit t, Fx f, int value, int rounds = 0, Unit source = null)
        {
            if (t == null || t.Downed || value <= 0) return false;
            int i = (int)f;
            if (FxInfo.IsNegative(f) && source != t)
            {
                if (t.Has(Fx.Mirror) && source != null && source.Alive && source.IsAlly != t.IsAlly)
                {
                    t.FxVal[(int)Fx.Mirror]--;
                    Log.Add(L.F("  {0}: 거울 — {1}을(를) {2}에게 되돌림", t.Name, FxName(f), source.Name));
                    return ApplyFx(source, f, value, rounds, null);
                }
                if (t.Has(Fx.Overcome))
                {
                    t.FxVal[(int)Fx.Overcome]--;
                    Log.Add(L.F("  {0}: 이겨 낸 몸 — {1}을(를) 막음", t.Name, FxName(f)));
                    EmitBuff(t, "resisted", 0);
                    return false;
                }
                int resist = t.FxImmune[i];
                if (resist > 0 && (resist >= 100 || Rng.Next(100) < resist))
                {
                    Log.Add(L.F("  {0}: {1}에 걸리지 않음 (상태이상 저항)", t.Name, FxName(f)));
                    EmitBuff(t, "resisted", 0);
                    return false;
                }
            }
            switch (FxInfo.Kind(f))
            {
                case FxKind.Stack:
                case FxKind.Fade: t.FxVal[i] += value; break;
                case FxKind.Decay: t.FxVal[i] = Math.Min(FxInfo.DecayMax, t.FxVal[i] + value); break;
                case FxKind.Rounds: t.FxVal[i] = Math.Max(t.FxVal[i], value); break;
                case FxKind.Valued:
                    bool forever = t.FxVal[i] > 0 && t.FxRounds[i] == 0;
                    t.FxVal[i] = Math.Max(t.FxVal[i], value);
                    t.FxRounds[i] = forever || rounds == 0 ? 0 : Math.Max(t.FxRounds[i], rounds);
                    break;
            }
            if (f == Fx.Bind) MoveToLast(t);
            Log.Add($"  {t.Name}: {L.T(FxName(f))} {value}" + (rounds > 0 ? L.F(" ({0}바퀴)", rounds) : ""));
            EmitBuff(t, FxInfo.Key(f), value);
            // 부적: 3중첩이 되면 1바퀴 속박, 그다음 0
            if (f == Fx.Talisman && t.Get(Fx.Talisman) >= FxInfo.TalismanBind)
            {
                t.FxVal[i] = 0;
                Log.Add(L.F("  {0}: 부적 {1}중첩 — 속박", t.Name, FxInfo.TalismanBind));
                ApplyFx(t, Fx.Bind, 1, 0, source);
            }
            return true;
        }

        /// <summary>상태이상 저항 걸기: 한 종류(key) 또는 나쁜 효과 전부(all). 보이기용 칸은 가장 큰 %.</summary>
        public void ApplyImmune(Unit t, string key, int percent, int rounds)
        {
            if (t == null || t.Downed || percent <= 0) return;
            for (int i = 0; i < FxInfo.Count; i++)
            {
                var f = (Fx)i;
                if (!FxInfo.IsNegative(f) || (key != "all" && FxInfo.Key(f) != key)) continue;
                bool forever = t.FxImmune[i] > 0 && t.FxImmuneRounds[i] == 0;
                t.FxImmune[i] = Math.Max(t.FxImmune[i], percent);
                t.FxImmuneRounds[i] = forever || rounds == 0 ? 0 : Math.Max(t.FxImmuneRounds[i], rounds);
            }
            SyncImmuneIcon(t);
            Log.Add(L.F("  {0}: 상태이상 저항 {1}%", t.Name, percent) + (rounds > 0 ? L.F(" ({0}바퀴)", rounds) : ""));
            EmitBuff(t, "status_resist", percent);
        }

        static void SyncImmuneIcon(Unit t)
        {
            int best = 0, rounds = 0;
            for (int i = 0; i < FxInfo.Count; i++)
                if (t.FxImmune[i] > best) { best = t.FxImmune[i]; rounds = t.FxImmuneRounds[i]; }
            t.FxVal[(int)Fx.StatusResist] = best;
            t.FxRounds[(int)Fx.StatusResist] = rounds;
        }

        public void ClearFx(Unit t, Fx f)
        {
            t.FxVal[(int)f] = 0;
            t.FxRounds[(int)f] = 0;
            if (f == Fx.StatusResist)
                for (int i = 0; i < FxInfo.Count; i++) { t.FxImmune[i] = 0; t.FxImmuneRounds[i] = 0; }
        }

        /// <summary>정화: 나쁜 효과를 없앤다. count 0 = 전부(다음 차례 에너지 감소 포함), N = 무작위 N개, only = 그 종류만.</summary>
        public void Cleanse(Unit t, int count = 0, Fx? only = null)
        {
            if (t.Downed) return;
            var on = Enumerable.Range(0, FxInfo.Count).Select(i => (Fx)i)
                .Where(f => FxInfo.IsNegative(f) && t.Has(f) && (only == null || f == only)).ToList();
            if (count > 0)
            {
                Rng.Shuffle(on);
                on = on.Take(count).ToList();
            }
            foreach (var f in on) ClearFx(t, f);
            if (count == 0 && only == null && t is AllyUnit a && a.PendingEnergy < 0) a.PendingEnergy = 0;
            Log.Add(L.F("  {0}: 나쁜 효과 정화 ({1}개)", t.Name, on.Count));
            EmitBuff(t, "cleanse", 0);
        }

        /// <summary>버프 삭제: 좋은 효과를 없앤다. count 0 = 전부, N = 무작위 N개, only = 그 종류만 (방어도 · 보호막은 「block」 · 「shield」로).</summary>
        public void Dispel(Unit t, int count = 0, string only = null)
        {
            if (t.Downed) return;
            if (only == "block") { t.Block = 0; Log.Add(L.F("  {0}: 방어도 삭제", t.Name)); return; }
            if (only == "shield") { t.Shield = 0; Log.Add(L.F("  {0}: 보호막 삭제", t.Name)); return; }
            var on = Enumerable.Range(0, FxInfo.Count).Select(i => (Fx)i)
                .Where(f => !FxInfo.IsNegative(f) && t.Has(f) && (only == null || FxInfo.Key(f) == only)).ToList();
            if (count > 0)
            {
                Rng.Shuffle(on);
                on = on.Take(count).ToList();
            }
            foreach (var f in on) ClearFx(t, f);
            if (on.Count > 0) Log.Add(L.F("  {0}: 좋은 효과 삭제 ({1}개)", t.Name, on.Count));
        }

        /// <summary>속박: 이번 바퀴에 아직 행동하지 않았으면 맨 뒤로 보낸다 (속도 0 = 그 바퀴 맨 마지막).</summary>
        void MoveToLast(Unit t)
        {
            int at = turnOrder.IndexOf(t);
            if (at <= turnIndex || at < 0) return;
            turnOrder.RemoveAt(at);
            turnOrder.Add(t);
        }

        /// <summary>새 바퀴: 방어도 · 보호막 정리 (월광은 보호막을 얻을 때) → 효과 줄이기 (속도 효과는 순서를 정한 뒤에 줄임).</summary>
        void RoundFxBeforeOrder()
        {
            foreach (var u in AllUnits)
            {
                // 보강이 있으면 방어도가 사라지지 않고 보호막이 더해짐
                u.Block = u.Has(Fx.Fortify) ? u.Block + u.Shield : u.Shield;
                u.Shield = 0;
                for (int i = 0; i < FxInfo.Count; i++)
                {
                    var f = (Fx)i;
                    if (f == Fx.SpeedUp || f == Fx.SpeedDown || f == Fx.StatusResist || u.FxVal[i] <= 0) continue;
                    switch (FxInfo.Kind(f))
                    {
                        case FxKind.Rounds:
                        case FxKind.Fade: u.FxVal[i]--; break;
                        case FxKind.Decay: u.FxVal[i] = Math.Max(0, u.FxVal[i] - FxInfo.DecayPerRound); break;
                        case FxKind.Valued:
                            if (u.FxRounds[i] > 0 && --u.FxRounds[i] == 0) u.FxVal[i] = 0;
                            break;
                    }
                }
                for (int i = 0; i < FxInfo.Count; i++)
                    if (u.FxImmune[i] > 0 && u.FxImmuneRounds[i] > 0 && --u.FxImmuneRounds[i] == 0) u.FxImmune[i] = 0;
                SyncImmuneIcon(u);
            }
        }

        /// <summary>속도 증가 · 감소: 바퀴 순서를 정할 때 쓰고 줄어든다 (1바퀴 = 다음 바퀴 순서에 한 번).</summary>
        void RoundFxAfterOrder()
        {
            foreach (var u in AllUnits)
                foreach (var f in new[] { Fx.SpeedUp, Fx.SpeedDown })
                {
                    int i = (int)f;
                    if (u.FxVal[i] > 0 && u.FxRounds[i] > 0 && --u.FxRounds[i] == 0) u.FxVal[i] = 0;
                }
        }

        /// <summary>보호막 얻기: 월광이면 + 중첩 (신지현 전용 효과).</summary>
        void GainShield(Unit u, int amount)
        {
            if (u == null || u.Downed || amount <= 0) return;
            u.Shield += amount + u.Get(Fx.Moonlight);
        }

        // ================= 독 =================

        /// <summary>독 피해: 방어도 · 저항을 거치지 않고 체력을 깎고, 중첩이 1 줄어든다 (이무기 독이면 안 줄어듦).</summary>
        void PoisonTick(Unit u)
        {
            if (u.Downed || !u.Has(Fx.Poison)) return;
            int dmg = u.Get(Fx.Poison);
            if (!u.Has(Fx.Venom)) u.FxVal[(int)Fx.Poison]--;
            int before = u.Hp;
            u.Hp -= dmg;
            bool killed = false;
            if (u.Hp <= 0) { u.Hp = 0; u.Downed = true; killed = true; }
            Log.Add(L.F("  {0}: {1} 피해 {2} → 체력 {3}", u.Name, FxName(Fx.Poison), dmg, u.Hp) + (killed ? L.T(" (쓰러짐)") : ""));
            EmitHit(u, u, 0, before - u.Hp, killed);
            if (killed) OnUnitDowned(u);
            else CheckLowHp(u);
            CheckBattleEnd();
        }

        /// <summary>공격 봉인 중에 못 쓰는 카드: 공격 카드.</summary>
        static bool IsAttackCard(CardDef c) => c.Type == CardType.Attack;

        /// <summary>회복 봉인 중에 못 쓰는 카드: 회복 · 재생이 들어간 카드.</summary>
        static bool IsHealCard(IEnumerable<EffectStep> steps) =>
            steps.Any(s => s.Op.StartsWith("heal") || (s.Op.StartsWith("fx") && s.Args.Count > 0 && s.Args[0] == "regen"));

        // ================= 피해 계산에 쓰는 값 =================

        /// <summary>저항: 저항 무시면 0 (취약보다 이김), 아니면 기본(물리 · 마법) + 저항 증가 - 취약 (음수까지).</summary>
        int ResistAgainst(Unit source, Unit target, AttackKind kind, bool pierce)
        {
            if (pierce || (source != null && source.Has(Fx.Pierce))) return 0;
            bool phys = kind == AttackKind.Physical;
            int up = target.Get(phys ? Fx.PhysResistUp : Fx.MagicResistUp);
            int vuln = target.Get(phys ? Fx.PhysVuln : Fx.MagicVuln);
            return target.Resist.Get(kind) + up - FxInfo.DecayPercent * vuln;
        }

        /// <summary>약화: 주는 피해 -5%/중첩.</summary>
        static int Weakened(Unit source, int raw) =>
            source.Has(Fx.Weak) ? Percent(raw, 100 - FxInfo.DecayPercent * source.Get(Fx.Weak)) : raw;

        static string FxName(Fx f) => Korean.Name(f);

        void EmitBuff(Unit u, string kind, int amount) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Buff, Target = u.UnitId, Amount = amount, HpAfter = u.Hp, Text = kind });
    }
}
