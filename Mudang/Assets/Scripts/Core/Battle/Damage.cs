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
        public Unit HitUnit;  // 실제로 맞은 대상 (대신 맞기로 바뀌었을 수 있음)
    }

    public sealed partial class Battle
    {
        /// <summary>
        /// 피해 처리: 약화로 줄이고 → 방어도가 먼저 막고 → 남은 피해에 저항(%)을 적용(반올림)해 체력을 깎는다.
        /// raw는 공격력 · 마법력까지 더한 값.
        /// </summary>
        public DamageResult DealDamage(Unit source, Unit target, int raw, AttackRange range, AttackKind kind, bool canCounter = true)
        {
            var result = new DamageResult();

            // 대신 맞기: 적이 노린 아군을 지키는 아군이 있으면 그쪽이 맞음 (카드 「지킴」 → 「대신 맞기」 효과 순)
            if (!source.IsAlly && target.IsAlly)
            {
                if (target.CoveredBy != null && target.CoveredBy.Alive) target = target.CoveredBy;
                else if (!target.Has(Fx.Guard))
                {
                    var guard = Allies.FirstOrDefault(a => a.Alive && a != target && a.Has(Fx.Guard));
                    if (guard != null) target = guard;
                }
            }
            result.HitUnit = target;
            if (raw <= 0 || target.Downed) return result;

            raw = Weakened(source, raw);
            raw = BeforeHit(source, target, raw);   // 패시브 (소담희 등)
            if (raw <= 0) return result;

            int blocked = Math.Min(target.Block, raw);
            target.Block -= blocked;
            result.Blocked = blocked;

            int rest = raw - blocked;
            if (rest > 0)
            {
                int resist = ResistAgainst(source, target, range, kind);
                int dmg = Math.Max(0, (int)Math.Round(rest * (100 - resist) / 100.0, MidpointRounding.AwayFromZero));
                int before = target.Hp;
                target.Hp -= dmg;
                if (target.Undying && target.Hp < 1) target.Hp = 1;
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
            OnHit(source, target, result);

            // 흡혈 · 계약: 체력을 깎은 만큼 회복 (방어도로 막힌 양은 회복하지 않음)
            if (result.HpLost > 0 && source.Alive)
            {
                if (source.Has(Fx.Lifesteal)) Heal(source, result.HpLost);
                else if (target.Has(Fx.Contract) && target.ContractOwner == source.UnitId) Heal(source, result.HpLost);
            }
            if (result.Killed) OnUnitDowned(target);

            // 반격 (카드 「반격 N」): 공격받을 때마다 (반격끼리는 다시 반격하지 않음)
            if (canCounter && target.Alive && target.Counter > 0 && source.Alive && target is AllyUnit counterer)
                DealDamage(counterer, source, target.Counter + counterer.PowerFor(counterer.Kind),
                    counterer.Range, counterer.Kind, canCounter: false);

            // 반격 (효과): 맞은 피해(방어도로 막은 양 포함)의 50%를 되받아침
            if (canCounter && target.Alive && target.Has(Fx.Reflect) && source.Alive && source != target)
            {
                int back = Percent(blocked + result.HpLost, FxInfo.ReflectPercent);
                if (back > 0)
                {
                    var r = DealDamage(target, source, back, range, kind, canCounter: false);
                    AfterReflect(target, r);
                }
            }

            return result;
        }

        /// <summary>회복: 회복 감소(-5%/중첩)를 적용한다. 실제로 오른 체력을 돌려준다.</summary>
        int Heal(Unit u, int amount)
        {
            if (u.Downed || amount <= 0) return 0;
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
    }
}
