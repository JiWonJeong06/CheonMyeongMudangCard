using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 버프 · 상태이상 처리 (15_효과_정리.md, 전체 임시). 지속 단위는 바퀴:
    /// 새 바퀴가 시작될 때(BeginRound) 바퀴 효과가 1씩, 약화 · 취약 · 회복 감소가 2씩 줄어든다.
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>
        /// 효과 걸기. 나쁜 효과는 상태이상 저항(%) 확률로 막힌다. 걸렸으면 true.
        /// value: 중첩 · 바퀴 · 크기 (종류마다), rounds: Valued 종류의 기간 (0 = 전투 내내).
        /// </summary>
        public bool ApplyFx(Unit t, Fx f, int value, int rounds = 0, Unit source = null)
        {
            if (t == null || t.Downed || value <= 0) return false;
            int i = (int)f;
            if (FxInfo.IsNegative(f) && t.Has(Fx.StatusResist) && Rng.Next(100) < t.Get(Fx.StatusResist))
            {
                Log.Add(L.F("  {0}: {1}에 걸리지 않음 (상태이상 저항)", t.Name, FxName(f)));
                EmitBuff(t, "resisted", 0);
                return false;
            }
            switch (FxInfo.Kind(f))
            {
                case FxKind.Stack: t.FxVal[i] += value; break;
                case FxKind.Decay: t.FxVal[i] = Math.Min(FxInfo.DecayMax, t.FxVal[i] + value); break;
                case FxKind.Rounds: t.FxVal[i] = Math.Max(t.FxVal[i], value); break;
                case FxKind.Valued:
                    bool forever = t.FxVal[i] > 0 && t.FxRounds[i] == 0;
                    t.FxVal[i] = Math.Max(t.FxVal[i], value);
                    t.FxRounds[i] = forever || rounds == 0 ? 0 : Math.Max(t.FxRounds[i], rounds);
                    break;
            }
            if (f == Fx.Contract && source != null) t.ContractOwner = source.UnitId;
            if (f == Fx.Stun) MoveToLast(t);
            Log.Add($"  {t.Name}: {L.T(FxName(f))} {value}" + (rounds > 0 ? L.F(" ({0}바퀴)", rounds) : ""));
            EmitBuff(t, FxInfo.Key(f), value);
            return true;
        }

        public void ClearFx(Unit t, Fx f)
        {
            t.FxVal[(int)f] = 0;
            t.FxRounds[(int)f] = 0;
            if (f == Fx.Contract) t.ContractOwner = 0;
        }

        /// <summary>부정한 효과 전부 없애기 (다음 차례 에너지 감소 포함).</summary>
        public void Cleanse(Unit t)
        {
            if (t.Downed) return;
            for (int i = 0; i < FxInfo.Count; i++) if (FxInfo.IsNegative((Fx)i)) ClearFx(t, (Fx)i);
            if (t is AllyUnit a && a.PendingEnergy < 0) a.PendingEnergy = 0;
            Log.Add(L.F("  {0}: 부정한 효과가 모두 사라짐", t.Name));
            EmitBuff(t, "cleanse", 0);
        }

        /// <summary>좋은 효과 1개 없애기: 걸려 있는 좋은 효과 중 무작위 하나 (「임시」 고르는 방법).</summary>
        public void DispelOne(Unit t)
        {
            var on = Enumerable.Range(0, FxInfo.Count).Select(i => (Fx)i)
                .Where(f => !FxInfo.IsNegative(f) && t.Has(f)).ToList();
            if (on.Count == 0) return;
            var f = Rng.Pick(on);
            ClearFx(t, f);
            Log.Add(L.F("  {0}: {1} 사라짐", t.Name, FxName(f)));
        }

        /// <summary>기절: 이번 바퀴에 아직 행동하지 않았으면 맨 뒤로 보낸다 (속도 0 = 그 바퀴 맨 마지막).</summary>
        void MoveToLast(Unit t)
        {
            int at = turnOrder.IndexOf(t);
            if (at <= turnIndex || at < 0) return;
            turnOrder.RemoveAt(at);
            turnOrder.Add(t);
        }

        /// <summary>새 바퀴: 방어도 · 보호막 정리 → 효과 줄이기 (속도 효과는 순서를 정한 뒤에 줄임).</summary>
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
                    if (f == Fx.SpeedUp || f == Fx.SpeedDown || u.FxVal[i] <= 0) continue;
                    switch (FxInfo.Kind(f))
                    {
                        case FxKind.Rounds: u.FxVal[i]--; break;
                        case FxKind.Decay: u.FxVal[i] = Math.Max(0, u.FxVal[i] - FxInfo.DecayPerRound); break;
                        case FxKind.Valued:
                            if (u.FxRounds[i] > 0 && --u.FxRounds[i] == 0) u.FxVal[i] = 0;
                            break;
                    }
                    if (u.FxVal[i] == 0 && f == Fx.Contract) u.ContractOwner = 0;
                }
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

        // ================= 출혈 · 독 · 화상 =================

        /// <summary>출혈 · 독 · 화상 피해: 방어도 · 저항을 거치지 않고 체력을 깎고, 중첩이 1 줄어든다 (「임시」 방어도 · 저항 무시).</summary>
        void DotTick(Unit u, Fx f)
        {
            if (u.Downed || !u.Has(f)) return;
            int dmg = u.Get(f);
            u.FxVal[(int)f]--;
            int before = u.Hp;
            u.Hp -= dmg;
            if (u.Undying && u.Hp < 1) u.Hp = 1;
            bool killed = false;
            if (u.Hp <= 0) { u.Hp = 0; u.Downed = true; killed = true; }
            Log.Add(L.F("  {0}: {1} 피해 {2} → 체력 {3}", u.Name, FxName(f), dmg, u.Hp) + (killed ? L.T(" (쓰러짐)") : ""));
            EmitHit(u, u, 0, before - u.Hp, killed);
            if (killed) OnUnitDowned(u);
            else CheckLowHp(u);
            CheckBattleEnd();
        }

        /// <summary>공격 봉인 중에 못 쓰는 카드: 공격 카드.</summary>
        static bool IsAttackCard(CardDef c) => c.Type == CardType.Attack;

        /// <summary>회복 봉인 중에 못 쓰는 카드: 회복 · 재생이 들어간 카드.</summary>
        static bool IsHealCard(IEnumerable<EffectStep> steps) =>
            steps.Any(s => s.Op.StartsWith("heal") || s.Op == "regen" || s.Op == "regen_allies");

        // ================= 피해 계산에 쓰는 값 =================

        /// <summary>저항: 저항 무시(공격하는 쪽) · 마법 저항 무시당함(마법)이면 0, 아니면 기본 + 저항 증가 - 취약 (음수까지).</summary>
        int ResistAgainst(Unit source, Unit target, AttackRange range, AttackKind kind)
        {
            if (source != null && source.Has(Fx.Pierce)) return 0;
            if (kind == AttackKind.Magic && target.Has(Fx.MagicExposed)) return 0;
            int down = !target.IsAlly && kind == AttackKind.Magic ? enemyMagicResistDown : 0; // 최랑 신내림 2
            return target.Resist.Get(range, kind) + target.Get(Fx.ResistUp) - FxInfo.DecayPercent * target.Get(Fx.Vulnerable) - down;
        }

        /// <summary>약화: 주는 피해 -5%/중첩.</summary>
        static int Weakened(Unit source, int raw) =>
            source.Has(Fx.Weak) ? Percent(raw, 100 - FxInfo.DecayPercent * source.Get(Fx.Weak)) : raw;

        static string FxName(Fx f) => Korean.Name(f);

        void EmitBuff(Unit u, string kind, int amount) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Buff, Target = u.UnitId, Amount = amount, HpAfter = u.Hp, Text = kind });
    }
}
