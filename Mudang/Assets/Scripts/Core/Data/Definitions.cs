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

        /// <summary>근거리 · 원거리 (CSV 「사거리」). 직업군과 따로 정한다.</summary>
        public AttackRange Range;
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
        public bool IsUltimate; // 궁극기 카드 (비용 0 · 소멸 · 게이지가 차면 손패에)
        public Rarity Rarity;
        public DesignStatus Status;

        public bool IsUnique => OwnerCharacterId != null;
    }

    /// <summary>콤보 (장단 한 토막, combos.csv). Beats = 소리 번호 (GameDatabase.Sounds 순서).</summary>
    public sealed class ComboDef
    {
        public string Name;
        public int[] Beats;
    }

    /// <summary>신내림 공통 트리 한 칸 (shinnaerim.csv): 단계마다 값 (원래 값에 더하지 않고 그 단계 값).</summary>
    public sealed class ShinNode
    {
        public string Key, Name;
        public readonly List<int> Values = new List<int>();   // [단계-1]
        public readonly List<int?> Prices = new List<int?>();  // 엽전 (비어 있으면 미정)
        public int MaxLevel => Values.Count;
        public int Value(int level) => level <= 0 ? 0 : Values[System.Math.Min(level, Values.Count) - 1];
    }

    /// <summary>
    /// 캐릭터 한 명의 신내림 단계 (판 밖 성장, 이 PC에 저장). 공통 트리 6칸 + 패시브 · 궁극기 (0 · 1 · 2).
    /// </summary>
    [System.Serializable]
    public sealed class ShinLevels
    {
        public int Hp, Power, Speed, Energy, Resist, Block, Passive, Ult;

        public int Get(string key)
        {
            switch (key)
            {
                case "hp": return Hp;
                case "power": return Power;
                case "speed": return Speed;
                case "energy": return Energy;
                case "resist": return Resist;
                case "block": return Block;
                case "passive": return Passive;
                case "ult": return Ult;
                default: return 0;
            }
        }

        public void Set(string key, int v)
        {
            switch (key)
            {
                case "hp": Hp = v; break;
                case "power": Power = v; break;
                case "speed": Speed = v; break;
                case "energy": Energy = v; break;
                case "resist": Resist = v; break;
                case "block": Block = v; break;
                case "passive": Passive = v; break;
                case "ult": Ult = v; break;
            }
        }

        public static readonly string[] Keys = { "hp", "power", "speed", "energy", "resist", "block", "passive", "ult" };

        public ShinLevels Copy() => (ShinLevels)MemberwiseClone();

        /// <summary>한 칸만 바꾼 복사본.</summary>
        public ShinLevels With(string key, int level) { var c = Copy(); c.Set(key, level); return c; }
    }

    public enum SkillKind { Passive, Ultimate }

    /// <summary>
    /// 캐릭터 패시브 · 궁극기 한 단계 (skills.csv, 14_원본 + 16번 요약). 단계 0 = 기본, 1 · 2 = 신내림.
    /// 신내림 단계는 원래 값에 더하지 않고 그 줄 값으로 바꾼다.
    /// </summary>
    public sealed class SkillDef
    {
        public string CharacterId, Name, Text, Memo;
        public string Change;   // 1 · 2단계: 앞 단계에서 바뀐 점만 (도감 기술 쪽, 2026-12-16 정지원)
        public SkillKind Kind;
        public int Level;
        /// <summary>패시브 값 (예: hp=50;block=15 → hp: 50, block: 15).</summary>
        public Dictionary<string, int> Params = new Dictionary<string, int>();
        /// <summary>궁극기: 게이지 최대치 · 카드.</summary>
        public int GaugeMax;
        public CardDef Card;

        public int P(string key, int fallback = 0) => Params.TryGetValue(key, out var v) ? v : fallback;

        public static string Key(string characterId, SkillKind kind, int level) => $"{characterId}/{kind}/{level}";
    }

    public sealed class EnemyDef
    {
        public string Id, Name, Group, Role, Memo;
        /// <summary>직업군 (수호 · 공격 · 지원). 지금은 표시만 (2026-12-14 정지원).</summary>
        public ClassRole Class;
        public EnemyTier Tier;
        public int MaxHp, Speed;
        public Resistances Resist;
        public EnemyRow Row;
        public bool HasPixelArt;
        /// <summary>노림 (2026-12-16 정지원): 한 명을 때릴 때 이 쪽을 고를 확률 (%). 나머지는 무작위. Aim = Front · Back · LowestHp, AimPercent 0 = 완전 무작위.</summary>
        public EnemyTarget Aim = EnemyTarget.Random;
        public int AimPercent;
    }

    /// <summary>
    /// 적 행동 하나 (enemy_actions.csv 한 줄). 적은 순서대로 행동하되 가끔 무작위로 다른 행동을 고른다.
    /// Phase 0 = 모든 단계, 1 · 2 = 보스 단계.
    /// </summary>
    public sealed class EnemyActionDef
    {
        public string EnemyId, Name, Memo, EffectScriptText;
        public int Phase, Order;
        /// <summary>적 카드 비용 (에너지) · 덱에 넣는 장수 (2026-12-16 정지원, 수치 임시).</summary>
        public int Cost, Copies = 2;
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
        /// <summary>강화 전 원래 장비 아이디 (원래 장비면 자기 아이디).</summary>
        public string BaseId;
        /// <summary>한 등급 위로 강화한 장비 (영웅이면 null).</summary>
        public EquipmentDef Next;
    }

    /// <summary>캐릭터 소개 · 해금 (character_info.csv 한 줄). 도감 · 대기실에서 씀.</summary>
    public sealed class HeroInfo
    {
        public string Id, Name, Title, Profile, Quote, Story;
        /// <summary>도감 「전투:」 한 줄. characters.csv에 없는 캐릭터(준비 중)만 씀, 있으면 그쪽 설명.</summary>
        public string Play;
        public ClassRole Role;
        /// <summary>물리 · 마법. 비어 있으면 아직 미정 (이름 미정 캐릭터).</summary>
        public AttackKind? Kind;
        /// <summary>소속 (스토리): 천명 · 인명 · 지명 · 호연파.</summary>
        public string Group;
        /// <summary>이름이 아직 없는 캐릭터 (「???」). 대기실에는 안 보이고 도감에만.</summary>
        public bool Unnamed => Name == "???";
        /// <summary>0 = 처음부터 열림, 0보다 크면 엽전 값, -1 = 준비 중 (아직 못 삼).</summary>
        public int Price;
        public bool Upcoming => Price < 0;
        public bool Default => Price == 0;
        public static readonly string[] Groups = { "천명", "인명", "지명", "호연파" }; // 도감 소속 탭 순서 (2026-12-14 정지원)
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
