using System;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    public struct DamageResult
    {
        public int Blocked;   // 방어도가 막은 양
        public int HpLost;    // 실제로 깎인 체력
        public bool Killed;
        public Unit HitUnit;  // 실제로 맞은 대상
    }

    public sealed partial class Battle
    {
        /// <summary>
        /// 피해 처리: 약화 · 흐름 · 넋 나감으로 바꾸고 → 패시브 → 표식(+) · 과녁(×1.5) · 결의(-) → 방어도가 먼저 막고 →
        /// 남은 피해에 저항(%)을 적용(반올림)해 체력을 깎는다. raw는 공격력 · 마법력까지 더한 값.
        /// isAttack = false면 반격 · 되비춤 피해 (다시 반격하지 않고, 표식 등을 쓰지 않음).
        /// </summary>
        public DamageResult DealDamage(Unit source, Unit target, int raw, AttackRange range, AttackKind kind, bool isAttack = true, bool pierce = false)
        {
            var result = new DamageResult { HitUnit = target };
            if (raw <= 0 || target.Downed) return result;

            bool marked = target.Has(Fx.Mark);
            raw = Weakened(source, raw);
            if (source.Has(Fx.Flow)) raw = Percent(raw, 100 + FxInfo.FlowPercent * source.Get(Fx.Flow));
            if (source.Has(Fx.Dazed)) raw = Percent(raw, FxInfo.DazedPercent);
            raw = BeforeHit(source, target, raw);   // 패시브 (최환조 · 구원 등)
            if (isAttack)
            {
                if (target.Has(Fx.Mark)) { raw += target.Get(Fx.Mark); target.FxVal[(int)Fx.Mark]--; }
                if (target.Has(Fx.Bullseye)) { raw = Percent(raw, FxInfo.BullseyePercent); target.FxVal[(int)Fx.Bullseye]--; }
            }
            if (target.Has(Fx.Resolve)) { raw -= target.Get(Fx.Resolve); target.FxVal[(int)Fx.Resolve]--; }
            if (raw <= 0) return result;

            int blockBefore = target.Block;
            int blocked = Math.Min(target.Block, raw);
            target.Block -= blocked;
            result.Blocked = blocked;

            int rest = raw - blocked;
            if (rest > 0)
            {
                int resist = ResistAgainst(source, target, kind, pierce);
                int dmg = Math.Max(0, (int)Math.Round(rest * (100 - resist) / 100.0, MidpointRounding.AwayFromZero));
                int before = target.Hp;
                target.Hp -= dmg;
                if (target.Hp <= 0)
                {
                    target.Hp = 0;
                    target.Downed = true;
                    result.Killed = true;
                    if (source is AllyUnit killer && !target.IsAlly) killer.KillsThisBattle++;
                    Log.Add(L.F("  {0} 쓰러짐", target.Name));
                }
                result.HpLost = before - target.Hp;
            }
            Log.Add(L.F("  {0} → {1}: 피해 {2} (방어도 {3} 막음, 체력 -{4}) 남은 체력 {5}", source.Name, target.Name, raw, blocked, result.HpLost, target.Hp));
            EmitHit(source, target, blocked, result.HpLost, result.Killed);
            NoteHitForGauge(source, target);
            NoteBlocked(target, blocked);
            OnHit(source, target, result);

            // 흡혈: 체력을 깎은 만큼 회복 (방어도로 막힌 양은 회복하지 않음)
            if (result.HpLost > 0 && source.Alive && source.Has(Fx.Lifesteal)) Heal(source, result.HpLost);
            if (result.Killed) OnUnitDowned(target);

            if (isAttack && source.Alive && source != target && target.Alive)
            {
                // 반격: 맞을 때마다 중첩만큼 돌려줌 (반격끼리는 다시 반격하지 않음)
                if (target.Has(Fx.Counter))
                    DealDamage(target, source, target.Get(Fx.Counter), range, target is AllyUnit ca ? ca.Kind : kind, isAttack: false);
                markedBeforeHit = marked;
                if (source.Alive) AfterHitPassives(source, target, blockBefore, kind);
            }
            return result;
        }

        /// <summary>회복: 축복(+중첩) → 회복 감소(-5%/중첩). 실제로 오른 체력을 돌려준다.</summary>
        int Heal(Unit u, int amount)
        {
            if (u.Downed || amount <= 0) return 0;
            amount += u.Get(Fx.Bless);
            if (u.Has(Fx.HealDown)) amount = Percent(amount, 100 - FxInfo.DecayPercent * u.Get(Fx.HealDown));
            int before = u.Hp;
            u.Hp = Math.Max(before, Math.Min(u.MaxHp, u.Hp + amount)); // 최대 체력보다 많으면(시험용) 줄이지 않음
            int gained = u.Hp - before;
            if (gained > 0) EmitHeal(u, gained);
            Log.Add(L.F("  {0}: 체력 +{1} → {2}", u.Name, gained, u.Hp));
            if (gained > 0 && resolvingCard) cardHealed = true;
            if (gained > 0) OnHealed(u, gained);
            return gained;
        }

        /// <summary>재생: 차례 시작에 중첩만큼 회복, 회복하면 1 줄어듦 (포만이면 안 줄어듦).</summary>
        void RegenTick(Unit u)
        {
            if (u.Downed || !u.Has(Fx.Regen)) return;
            Heal(u, u.Get(Fx.Regen));
            if (!u.Has(Fx.Full)) u.FxVal[(int)Fx.Regen]--;
        }
    }
}
