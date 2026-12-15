using System;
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
        /// 피해 처리: 방어도가 먼저 막고 → 남은 피해에 저항(%)을 적용(반올림)해 체력을 깎는다.
        /// raw는 공격력 · 마법력까지 더한 값.
        /// </summary>
        public DamageResult DealDamage(Unit source, Unit target, int raw, AttackRange range, AttackKind kind, bool canCounter = true)
        {
            var result = new DamageResult();

            // 대신 맞기: 적이 노린 아군을 지키는 아군이 있으면 그쪽이 맞음
            if (!source.IsAlly && target.IsAlly && target.CoveredBy != null && target.CoveredBy.Alive)
                target = target.CoveredBy;
            result.HitUnit = target;
            if (raw <= 0 || target.Downed) return result;

            int blocked = Math.Min(target.Block, raw);
            target.Block -= blocked;
            result.Blocked = blocked;

            int rest = raw - blocked;
            if (rest > 0)
            {
                int resist = target.Resist.Get(range, kind);
                int dmg = (int)Math.Round(rest * (100 - resist) / 100.0, MidpointRounding.AwayFromZero);
                int before = target.Hp;
                target.Hp -= dmg;
                if (target.Undying && target.Hp < 1) target.Hp = 1;
                if (target.Hp <= 0)
                {
                    target.Hp = 0;
                    target.Downed = true;
                    result.Killed = true;
                    if (source is AllyUnit killer && !target.IsAlly) killer.KillsThisBattle++;
                    Log.Add($"  {target.Name} 쓰러짐");
                }
                result.HpLost = before - target.Hp;
            }
            Log.Add($"  {source.Name} → {target.Name}: 피해 {raw} (방어도 {blocked} 막음, 체력 -{result.HpLost}) 남은 체력 {target.Hp}");
            EmitHit(source, target, blocked, result.HpLost, result.Killed);

            // 반격: 공격받을 때마다 (반격끼리는 다시 반격하지 않음)
            if (canCounter && target.Alive && target.Counter > 0 && source.Alive && target is AllyUnit counterer)
                DealDamage(counterer, source, target.Counter + counterer.PowerFor(counterer.Kind),
                    counterer.Range, counterer.Kind, canCounter: false);

            return result;
        }

        void Heal(Unit u, int amount)
        {
            if (u.Downed || amount <= 0) return;
            int before = u.Hp;
            u.Hp = Math.Min(u.MaxHp, u.Hp + amount);
            if (u.Hp > before) EmitHeal(u, u.Hp - before);
            Log.Add($"  {u.Name}: 체력 +{u.Hp - before} → {u.Hp}");
        }
    }
}
