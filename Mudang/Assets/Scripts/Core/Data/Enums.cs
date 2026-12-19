using System;
using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>직업군 3개: 수호 · 공격 · 지원 (2026-12-14 정지원 결정).</summary>
    public enum ClassRole { Guardian, Attack, Support }

    /// <summary>물리 · 마법. 카드를 쓰는 캐릭터가 정한다.</summary>
    public enum AttackKind { Physical, Magic }

    /// <summary>근거리 · 원거리. 캐릭터마다 CSV 「사거리」로 정한다.</summary>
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
        StrongestAlly,       // 가장 강한 아군 (공격력·마법력 → 최대 체력 → 현재 체력 → 무작위)
        StrongestEnemy,      // 가장 강한 적 (같은 기준)
    }

    public enum Rarity { Common, Rare, Epic, Legendary, Transcendent }

    /// <summary>카드가 기획에서 확정됐는지, 아직 추천안인지.</summary>
    public enum DesignStatus { Confirmed, Proposed }

    public enum EnemyTier { Normal, Elite, Boss }

    public enum EnemyRow { Front, Back }

    /// <summary>장비 칸 4종. 같은 종류는 교체.</summary>
    public enum EquipSlot { Weapon, Armor, Accessory, Talisman }

    /// <summary>지도 칸 종류 · 전투 구성 종류.</summary>
    public enum NodeType { Battle, Elite, Boss, CardShop, EquipShop, Rest }

    /// <summary>적 행동의 대상 (적 기준). 아군 쪽: 선두 · 후방 · 무작위 · 전체 · 체력 최저 / 적 쪽: 자신 · 동료 전체.</summary>
    public enum EnemyTarget { Front, Back, Random, AllParty, LowestHp, Self, AllFoes }

    /// <summary>CSV에 적힌 한국어 낱말 ↔ 코드 값.</summary>
    public static class Korean
    {
        static readonly Dictionary<string, ClassRole> roles = new Dictionary<string, ClassRole>
        {
            { "수호", ClassRole.Guardian }, { "공격", ClassRole.Attack }, { "지원", ClassRole.Support },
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
            { "가장 강한 아군", CardTarget.StrongestAlly }, { "가장 강한 적", CardTarget.StrongestEnemy },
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

        static readonly Dictionary<string, AttackRange> ranges = new Dictionary<string, AttackRange>
        {
            { "근거리", AttackRange.Melee }, { "원거리", AttackRange.Ranged },
        };

        static readonly Dictionary<string, EnemyTarget> enemyTargets = new Dictionary<string, EnemyTarget>
        {
            { "선두", EnemyTarget.Front }, { "후방", EnemyTarget.Back }, { "무작위", EnemyTarget.Random },
            { "전체", EnemyTarget.AllParty }, { "체력 최저", EnemyTarget.LowestHp },
            { "자신", EnemyTarget.Self }, { "동료 전체", EnemyTarget.AllFoes },
        };

        static readonly Dictionary<string, EquipSlot> slots = new Dictionary<string, EquipSlot>
        {
            { "무기", EquipSlot.Weapon }, { "방어구", EquipSlot.Armor }, { "장신구", EquipSlot.Accessory }, { "부적", EquipSlot.Talisman },
        };

        static readonly Dictionary<string, NodeType> nodeTypes = new Dictionary<string, NodeType>
        {
            { "일반", NodeType.Battle }, { "엘리트", NodeType.Elite }, { "보스", NodeType.Boss },
            { "카드 상점", NodeType.CardShop }, { "장비 상점", NodeType.EquipShop }, { "휴식", NodeType.Rest },
        };

        public static bool TrySlot(string s, out EquipSlot v) => slots.TryGetValue(s, out v);
        public static bool TryNodeType(string s, out NodeType v) => nodeTypes.TryGetValue(s, out v);

        public static string Name(EquipSlot v) { foreach (var kv in slots) if (kv.Value == v) return kv.Key; return v.ToString(); }
        public static string Name(NodeType v) { foreach (var kv in nodeTypes) if (kv.Value == v) return kv.Key; return v.ToString(); }
        public static string Name(Rarity v) { foreach (var kv in rarities) if (kv.Value == v) return kv.Key; return v.ToString(); }
        static readonly string[] fxNames =
        {
            "보강", "반격", "재생", "축복", "흡혈", "도발", "저항 무시", "속도 증가", "물리 저항 증가", "마법 저항 증가",
            "상태이상 저항", "결의", "월광", "거울", "흐름", "이겨 낸 몸", "포만", "길운", "오방 기운",
            "표식", "독", "속박", "공격 봉인", "회복 봉인", "약화", "물리 취약", "마법 취약", "회복 감소", "심판",
            "속도 감소", "명부", "과녁", "이무기 독", "넋 나감", "부적",
        };

        /// <summary>버프 · 상태이상 이름 (로그용. 화면 글은 ui_texts의 fxname.*).</summary>
        public static string Name(Fx f) => fxNames[(int)f];

        public static string Name(AttackKind v) { foreach (var kv in kinds) if (kv.Value == v) return kv.Key; return v.ToString(); }

        public static bool TryRange(string s, out AttackRange v) => ranges.TryGetValue(s, out v);
        public static bool TryEnemyTarget(string s, out EnemyTarget v) => enemyTargets.TryGetValue(s, out v);

        public static string Name(EnemyTarget t)
        {
            foreach (var kv in enemyTargets) if (kv.Value == t) return kv.Key;
            return t.ToString();
        }

        public static bool TryRole(string s, out ClassRole v) => roles.TryGetValue(s, out v);
        public static bool TryKind(string s, out AttackKind v) => kinds.TryGetValue(s, out v);
        public static bool TryCardType(string s, out CardType v) => cardTypes.TryGetValue(s, out v);
        public static bool TryTarget(string s, out CardTarget v) => targets.TryGetValue(s, out v);
        public static bool TryRarity(string s, out Rarity v) => rarities.TryGetValue(s, out v);
        public static bool TryStatus(string s, out DesignStatus v) => statuses.TryGetValue(s, out v);
        public static bool TryTier(string s, out EnemyTier v) => tiers.TryGetValue(s, out v);
        public static bool TryRow(string s, out EnemyRow v) => rows.TryGetValue(s, out v);

        public static string Name(ClassRole role)
        {
            foreach (var kv in roles) if (kv.Value == role) return kv.Key;
            throw new ArgumentOutOfRangeException(nameof(role));
        }
    }
}
