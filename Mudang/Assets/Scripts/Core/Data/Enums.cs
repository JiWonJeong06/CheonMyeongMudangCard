using System;
using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>직업군 (역할 4개).</summary>
    public enum ClassRole { Tank, Melee, Ranged, Support }

    /// <summary>물리 · 마법. 카드를 쓰는 캐릭터가 정한다.</summary>
    public enum AttackKind { Physical, Magic }

    /// <summary>근거리 · 원거리. 직업군이 정한다.</summary>
    public enum AttackRange { Melee, Ranged }

    /// <summary>카드 종류. Power = 지속 (전투 내내 효과).</summary>
    public enum CardType { Attack, Skill, Power }

    public enum CardTarget
    {
        Front,               // 선두
        Back,                // 후방
        Chosen,              // 지정 (적)
        Random,              // 무작위 (적)
        AllEnemies,          // 전체 (적)
        Self,                // 자신
        ChosenAlly,          // 지정 아군
        AllAllies,           // 아군 전체
        AllAlliesExceptSelf, // 아군 전체(자신 제외)
        DownedAlly,          // 쓰러진 아군
    }

    public enum Rarity { Common, Rare, Epic, Legendary, Transcendent }

    /// <summary>카드가 기획에서 확정됐는지, 아직 추천안인지.</summary>
    public enum DesignStatus { Confirmed, Proposed }

    public enum EnemyTier { Normal, Elite, Boss }

    public enum EnemyRow { Front, Back }

    /// <summary>CSV에 적힌 한국어 낱말 ↔ 코드 값.</summary>
    public static class Korean
    {
        static readonly Dictionary<string, ClassRole> roles = new Dictionary<string, ClassRole>
        {
            { "탱커", ClassRole.Tank }, { "근접", ClassRole.Melee },
            { "원거리", ClassRole.Ranged }, { "지원가", ClassRole.Support },
        };

        static readonly Dictionary<string, AttackKind> kinds = new Dictionary<string, AttackKind>
        {
            { "물리", AttackKind.Physical }, { "마법", AttackKind.Magic },
        };

        static readonly Dictionary<string, CardType> cardTypes = new Dictionary<string, CardType>
        {
            { "공격", CardType.Attack }, { "스킬", CardType.Skill }, { "지속", CardType.Power },
        };

        static readonly Dictionary<string, CardTarget> targets = new Dictionary<string, CardTarget>
        {
            { "선두", CardTarget.Front }, { "후방", CardTarget.Back }, { "지정", CardTarget.Chosen },
            { "무작위", CardTarget.Random }, { "전체", CardTarget.AllEnemies }, { "자신", CardTarget.Self },
            { "지정 아군", CardTarget.ChosenAlly }, { "아군 전체", CardTarget.AllAllies },
            { "아군 전체(자신 제외)", CardTarget.AllAlliesExceptSelf }, { "쓰러진 아군", CardTarget.DownedAlly },
        };

        static readonly Dictionary<string, Rarity> rarities = new Dictionary<string, Rarity>
        {
            { "일반", Rarity.Common }, { "희귀", Rarity.Rare }, { "영웅", Rarity.Epic },
            { "전설", Rarity.Legendary }, { "초월", Rarity.Transcendent },
        };

        static readonly Dictionary<string, DesignStatus> statuses = new Dictionary<string, DesignStatus>
        {
            { "확정", DesignStatus.Confirmed }, { "추천안", DesignStatus.Proposed },
        };

        static readonly Dictionary<string, EnemyTier> tiers = new Dictionary<string, EnemyTier>
        {
            { "일반", EnemyTier.Normal }, { "엘리트", EnemyTier.Elite }, { "보스", EnemyTier.Boss },
        };

        static readonly Dictionary<string, EnemyRow> rows = new Dictionary<string, EnemyRow>
        {
            { "앞", EnemyRow.Front }, { "뒤", EnemyRow.Back },
        };

        public static bool TryRole(string s, out ClassRole v) => roles.TryGetValue(s, out v);
        public static bool TryKind(string s, out AttackKind v) => kinds.TryGetValue(s, out v);
        public static bool TryCardType(string s, out CardType v) => cardTypes.TryGetValue(s, out v);
        public static bool TryTarget(string s, out CardTarget v) => targets.TryGetValue(s, out v);
        public static bool TryRarity(string s, out Rarity v) => rarities.TryGetValue(s, out v);
        public static bool TryStatus(string s, out DesignStatus v) => statuses.TryGetValue(s, out v);
        public static bool TryTier(string s, out EnemyTier v) => tiers.TryGetValue(s, out v);
        public static bool TryRow(string s, out EnemyRow v) => rows.TryGetValue(s, out v);

        public static AttackRange RangeOf(ClassRole role) =>
            role == ClassRole.Tank || role == ClassRole.Melee ? AttackRange.Melee : AttackRange.Ranged;

        public static string Name(ClassRole role)
        {
            foreach (var kv in roles) if (kv.Value == role) return kv.Key;
            throw new ArgumentOutOfRangeException(nameof(role));
        }
    }
}
