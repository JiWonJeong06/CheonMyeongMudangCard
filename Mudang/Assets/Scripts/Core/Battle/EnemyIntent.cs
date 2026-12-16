using System.Collections.Generic;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 적의 다음 행동 (뒤집힌 카드). 대상은 행동을 정할 때 미리 골라 둔다 → 대상 힌트로 보여 줌.
    /// </summary>
    public sealed class EnemyIntent
    {
        public EnemyActionDef Action;
        public Unit Target;            // 미리 고른 아군 대상 (전체 · 자신 · 동료 전체면 null)

        public string Name => Action.Name;
        public EnemyTarget TargetType => Action.Target;

        public EnemyIntent(EnemyActionDef action) { Action = action; }

        /// <summary>피해만 주는 간단한 행동 (행동 데이터가 없는 적 · 테스트용).</summary>
        public static EnemyIntent Attack(string name, EnemyTarget target, int damage,
            AttackRange range = AttackRange.Melee, AttackKind kind = AttackKind.Physical)
        {
            var steps = new List<EffectStep> { new EffectStep("dmg", new[] { damage.ToString() }) };
            return new EnemyIntent(new EnemyActionDef
            {
                Name = name, Target = target, Range = range, Kind = kind, Effects = steps, EffectScriptText = "dmg:" + damage,
            });
        }
    }

    /// <summary>
    /// enemy_actions.csv에 행동이 없는 적(시험용 적 등)이 쓰는 기본 행동: 선두에게 근거리 물리 피해 5 + 최대 체력의 10%.
    /// </summary>
    public static class TempEnemyBrain
    {
        public static int TempDamage(EnemyUnit e) => 5 + e.MaxHp / 10;

        public static EnemyIntent Choose(EnemyUnit e) => EnemyIntent.Attack(L.T("기본 공격"), EnemyTarget.Front, TempDamage(e));
    }
}
