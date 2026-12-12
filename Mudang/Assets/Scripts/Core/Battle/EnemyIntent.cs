using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 적의 다음 행동 (뒤집힌 카드). 대상은 행동을 정할 때 미리 골라 둔다 → 대상 힌트로 보여 줌.
    /// </summary>
    public sealed class EnemyIntent
    {
        public string Name;
        public CardTarget TargetType;  // 적 기준: Front/Back/Chosen/Random/AllEnemies = 아군 쪽
        public Unit Target;            // 미리 고른 대상 (전체 공격이면 null)
        public int Damage;
        public int Hits = 1;
        public AttackRange Range;
        public AttackKind Kind;
    }

    /// <summary>
    /// 「임시」 적 행동. 일반 15종 · 엘리트 · 보스 행동은 5단계에서 정지원이 확정한 초안으로 바꾼다.
    /// 지금은 모든 적이 「선두에게 근거리 물리 피해」만 한다.
    /// </summary>
    public static class TempEnemyBrain
    {
        /// <summary>임시 피해량 = 5 + 최대 체력의 10%.</summary>
        public static int TempDamage(EnemyUnit e) => 5 + e.MaxHp / 10;

        public static EnemyIntent Choose(EnemyUnit e)
        {
            return new EnemyIntent
            {
                Name = "기본 공격 (임시)",
                TargetType = CardTarget.Front,
                Damage = TempDamage(e),
                Range = AttackRange.Melee,
                Kind = AttackKind.Physical,
            };
        }
    }
}
