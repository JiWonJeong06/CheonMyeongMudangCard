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

        /// <summary>4종 모두 +n (장비).</summary>
        public Resistances Plus(int n) => new Resistances(MeleePhysical + n, MeleeMagic + n, RangedPhysical + n, RangedMagic + n);

        public int Get(AttackRange range, AttackKind kind) =>
            range == AttackRange.Melee
                ? (kind == AttackKind.Physical ? MeleePhysical : MeleeMagic)
                : (kind == AttackKind.Physical ? RangedPhysical : RangedMagic);
    }

    public sealed class CharacterDef
    {
        public string Id, Name, Memo;
        /// <summary>대기실 설명 칸에 보이는 짧은 소개 (CSV 「설명」).</summary>
        public string Description;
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

        /// <summary>강화한 카드면 원래 카드 아이디와 갈래(A · B), 아니면 null.</summary>
        public string BaseId, UpgradePath;
        public bool IsUpgraded => BaseId != null;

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

    /// <summary>장비 (equipment.csv 한 줄). 등급은 일반 · 희귀 · 영웅 3단계.</summary>
    public sealed class EquipmentDef
    {
        public string Id, Name, Text, Memo, EffectScriptText;
        public EquipSlot Slot;
        public Rarity Grade;
        public int? N, M;
        public List<EffectStep> Effects = new List<EffectStep>();
    }

    public static class EquipStats
    {
        /// <summary>장비들의 효과 op 값 합계 (예: max_hp).</summary>
        public static int Sum(IEnumerable<EquipmentDef> equipment, string op)
        {
            int total = 0;
            if (equipment == null) return 0;
            foreach (var e in equipment)
                foreach (var s in e.Effects)
                    if (s.Op == op) total += s.Int(0, e.N, e.M);
            return total;
        }
    }

    /// <summary>전투 구성 (encounters.csv 한 줄): 어느 층에서 어떤 적들이 나오는지.</summary>
    public sealed class EncounterDef
    {
        public string Id, Memo;
        public NodeType Kind;
        public int MinFloor, MaxFloor, Weight;
        public List<string> EnemyIds = new List<string>();
    }
}
