using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>저항 4종 (% 감소).</summary>
    public readonly struct Resistances
    {
        public readonly int MeleePhysical, MeleeMagic, RangedPhysical, RangedMagic;

        public Resistances(int meleePhysical, int meleeMagic, int rangedPhysical, int rangedMagic)
        {
            MeleePhysical = meleePhysical; MeleeMagic = meleeMagic;
            RangedPhysical = rangedPhysical; RangedMagic = rangedMagic;
        }

        public int Get(AttackRange range, AttackKind kind) =>
            range == AttackRange.Melee
                ? (kind == AttackKind.Physical ? MeleePhysical : MeleeMagic)
                : (kind == AttackKind.Physical ? RangedPhysical : RangedMagic);
    }

    public sealed class CharacterDef
    {
        public string Id, Name, Memo;
        public ClassRole Role;
        public AttackKind Kind;
        public int MaxHp, Speed, EnergyPerTurn, EnergyMax, HandSize;
        public Resistances Resist;

        /// <summary>근거리 · 원거리는 직업군이 정한다.</summary>
        public AttackRange Range => Korean.RangeOf(Role);
    }

    public sealed class CardDef
    {
        public string Id, Name, Text, UpgradeA, UpgradeB, Memo;

        /// <summary>CSV 「소속」 그대로: 캐릭터 이름 또는 직업군 이름.</summary>
        public string Owner;

        /// <summary>직업군 공통 카드면 그 직업군, 캐릭터 고유 카드면 null.</summary>
        public ClassRole? OwnerRole;

        /// <summary>캐릭터 고유 카드면 그 캐릭터 아이디, 직업군 공통 카드면 null.</summary>
        public string OwnerCharacterId;

        public int Cost;
        public CardType Type;
        public CardTarget Target;
        public int? N, M;
        public string EffectScriptText;
        public List<EffectStep> Effects;
        public bool Exhaust; // 소멸
        public Rarity Rarity;
        public DesignStatus Status;

        public bool IsUnique => OwnerCharacterId != null;
    }

    public sealed class EnemyDef
    {
        public string Id, Name, Group, Role, Memo;
        public EnemyTier Tier;
        public int MaxHp, Speed;
        public Resistances Resist;
        public EnemyRow Row;
        public bool HasPixelArt;
    }

    /// <summary>
    /// 적 행동 하나 (enemy_actions.csv 한 줄). 적은 순서대로 행동하되 가끔 무작위로 다른 행동을 고른다.
    /// Phase 0 = 모든 단계, 1 · 2 = 보스 단계.
    /// </summary>
    public sealed class EnemyActionDef
    {
        public string EnemyId, Name, Memo, EffectScriptText;
        public int Phase, Order;
        public EnemyTarget Target;
        public AttackRange Range;
        public AttackKind Kind;
        public int? N, M;
        public List<EffectStep> Effects = new List<EffectStep>();
    }
}
