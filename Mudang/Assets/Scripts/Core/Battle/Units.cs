using System.Collections.Generic;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>전투 중 카드 한 장. 같은 카드가 덱에 여러 장 있어도 InstanceId로 구분한다.</summary>
    public sealed class CardInstance
    {
        public readonly int InstanceId;
        public readonly CardDef Def;

        /// <summary>장단 소리 (GameDatabase.Sounds 번호). 뽑을 때마다 새로 정해진다. -1 = 없음 (궁극기 카드).</summary>
        public int Sound = -1;

        public CardInstance(int instanceId, CardDef def) { InstanceId = instanceId; Def = def; }

        public override string ToString() => $"{Def.Name}#{InstanceId}";
    }

    /// <summary>아군 · 적 공통.</summary>
    public abstract class Unit
    {
        public readonly int UnitId;
        public readonly string Name;
        public readonly int MaxHp;
        public readonly int Speed;
        public readonly Resistances Resist;

        public int Hp;
        public int Block;          // 방어도: 다음 바퀴가 시작될 때 사라짐
        public int Shield;         // 보호막: 다음 바퀴가 시작될 때 방어도로 바뀜 (그전엔 피해를 막지 않음)
        public int AttackPower;    // 공격력 (물리 피해에 더함) = 전투 내내 + 이번 차례 몫(TempAttack)
        public int SpellPower;     // 마법력 (마법 피해에 더함) = 전투 내내 + 이번 차례 몫(TempSpell)
        /// <summary>카드로 얻은 공격력 · 마법력: 받은 캐릭터의 차례가 끝나면 사라짐 (15번 문서, 2026-12-18 정지원).</summary>
        public int TempAttack, TempSpell;
        public bool Downed;        // 쓰러짐

        // 버프 · 상태이상 (StatusDefs.cs). 값 · 남은 바퀴
        public readonly int[] FxVal = new int[FxInfo.Count];
        public readonly int[] FxRounds = new int[FxInfo.Count];
        /// <summary>상태이상 저항: 종류마다 % · 남은 바퀴 (0이면 전투 내내). 100% = 면역.</summary>
        public readonly int[] FxImmune = new int[FxInfo.Count];
        public readonly int[] FxImmuneRounds = new int[FxInfo.Count];

        public int Get(Fx f) => FxVal[(int)f];
        public bool Has(Fx f) => FxVal[(int)f] > 0;

        /// <summary>지금 속도: 속박이면 0, 아니면 기본 + 속도 증가 - 속도 감소 (0 아래로는 안 내려감).</summary>
        public int CurSpeed => Has(Fx.Bind) ? 0 : System.Math.Max(0, Speed + Get(Fx.SpeedUp) - Get(Fx.SpeedDown));

        protected Unit(int unitId, string name, int maxHp, int speed, Resistances resist)
        {
            UnitId = unitId; Name = name; MaxHp = maxHp; Hp = maxHp; Speed = speed; Resist = resist;
        }

        public abstract bool IsAlly { get; }
        public bool Alive => !Downed;

        public int PowerFor(AttackKind kind) => kind == AttackKind.Physical ? AttackPower : SpellPower;

        /// <summary>전투 내내 가는 공격력 · 마법력 (패시브 · 장비 · 영력).</summary>
        public void AddPower(AttackKind kind, int amount)
        {
            if (kind == AttackKind.Physical) AttackPower += amount; else SpellPower += amount;
        }

        /// <summary>이번 차례 공격력 · 마법력 (카드): 받은 캐릭터의 차례가 끝나면 사라짐.</summary>
        public void AddTempPower(AttackKind kind, int amount)
        {
            AddPower(kind, amount);
            if (kind == AttackKind.Physical) TempAttack += amount; else TempSpell += amount;
        }

        /// <summary>차례 끝: 이번 차례 몫을 뺌.</summary>
        public void ClearTempPower()
        {
            AttackPower -= TempAttack; SpellPower -= TempSpell;
            TempAttack = 0; TempSpell = 0;
        }

        public override string ToString() => Name;
    }

    public sealed class AllyUnit : Unit
    {
        public readonly CharacterDef Def;
        public readonly int Slot; // 진형: 0 = 앞, 1 = 가운데, 2 = 뒤

        public readonly List<CardInstance> DrawPile = new List<CardInstance>();
        public readonly List<CardInstance> Hand = new List<CardInstance>();
        public readonly List<CardInstance> DiscardPile = new List<CardInstance>();
        public readonly List<CardInstance> ExhaustPile = new List<CardInstance>(); // 소멸한 카드
        public readonly List<CardInstance> PowersInPlay = new List<CardInstance>(); // 낸 지속 카드

        public int Energy;
        public int KillsThisBattle;

        // 패시브 · 궁극기 (skills.csv). 단계 = 신내림
        public int PassiveLevel, UltLevel;
        public SkillDef Passive, Ult;
        public int Gauge;                  // 궁극기 게이지 (전투가 끝나면 0: 전투마다 새로 만듦)
        public int GaugeMax => Ult?.GaugeMax ?? 0;
        public bool GaugeFull => Ult != null && Gauge >= GaugeMax;
        public ClassRole RoleNow;          // 지금 직업군 (한주원 「배반자」로 바뀔 수 있음)
        public int NextCardCostDown;
        public readonly List<int> Beats = new List<int>(); // 이번 차례에 낸 카드 소리 (콤보 확인용)
        public bool ComboThisTurn;
        public bool IsSummon;              // 소환된 아군: 덱 없이 자동 행동, 전투가 끝나면 사라짐
        public readonly Dictionary<string, int> PassiveCount = new Dictionary<string, int>(); // 패시브 발동 횟수 (이름 → 횟수)
        public int PendingEnergy;          // 에너지 전달: 다음 차례 시작 때 더함
        public int PowerOnAttack;          // 지속 「공격 강화」
        public int ChosenBackBonus;        // 지속 「정밀 조준」

        // 내 차례 동안만 유지
        public int AttacksPlayedThisTurn;
        public int NextAttackCostDown;
        public int NextAttackDamageUp;
        public readonly HashSet<int> EnemiesAttackedThisTurn = new HashSet<int>();

        public readonly List<EquipmentDef> Equipment;

        // 장비: 첫 차례에만
        public int FirstTurnExtraDraw;
        public int FirstTurnAttackUp;

        /// <summary>신내림 공통 트리로 더해진 값 (최대 체력 · 속도 · 저항). 판 모습에 실어 보냄.</summary>
        public readonly int BonusHp, BonusSpeed, BonusResist;

        public AllyUnit(int unitId, CharacterDef def, int slot, int hp, List<EquipmentDef> equipment = null,
                        int bonusHp = 0, int bonusSpeed = 0, int bonusResist = 0)
            : base(unitId, def.Name,
                   def.MaxHp + EquipStats.Sum(equipment, "max_hp") + bonusHp,
                   def.Speed + EquipStats.Sum(equipment, "speed") + bonusSpeed,
                   def.Resist.Plus(EquipStats.Sum(equipment, "resist") + bonusResist))
        {
            BonusHp = bonusHp; BonusSpeed = bonusSpeed; BonusResist = bonusResist;
            Def = def; Slot = slot; Hp = System.Math.Min(hp, MaxHp); RoleNow = def.Role;
            Equipment = equipment ?? new List<EquipmentDef>();
            if (Hp <= 0) { Hp = 0; Downed = true; }
        }

        public override bool IsAlly => true;
        public AttackKind Kind => Def.Kind;
        public AttackRange Range => Def.Range;
    }

    public sealed class EnemyUnit : Unit
    {
        public readonly EnemyDef Def;
        public EnemyRow Row;             // 엘리트 전투에서는 엘리트 = 뒷줄, 호위 원귀 = 앞줄 (Battle이 정함)
        public readonly int Order; // 같은 줄 안에서의 순서

        /// <summary>뒤집힌 카드: 다음에 할 행동. 손님에게는 대상 힌트만 보낸다.</summary>
        public EnemyIntent Intent;       // 시험용 EnemyBrain을 쓸 때만 (기본은 카드 · 에너지)

        // 적 카드 (2026-12-16 정지원): 캐릭터와 같은 규칙. 차례마다 에너지 +3 (최대 10, 남으면 모음), 손패 5장, 쓴 카드는 버린 더미로
        public int Energy;
        public int PendingEnergy;        // 장비 「첫 차례 에너지」 등: 다음 차례 시작 때 더함
        public int ExtraDraw;            // 장비 「첫 차례 카드 더 뽑기」
        public readonly List<EnemyActionDef> DrawPile = new List<EnemyActionDef>();
        public readonly List<EnemyActionDef> Hand = new List<EnemyActionDef>();
        public readonly List<EnemyActionDef> DiscardPile = new List<EnemyActionDef>();
        /// <summary>다음 차례에 낼 카드 (머리 위에 장수만 보임, 내용 · 대상은 숨김).</summary>
        public readonly List<EnemyActionDef> Planned = new List<EnemyActionDef>();
        public readonly List<EquipmentDef> Equipment;
        /// <summary>머리 위에 보일 「낼 카드 장수」.</summary>
        public int CardsNext => Intent != null ? 1 : Planned.Count;

        public int ActionIndex;          // 정해진 순서에서 다음 행동 위치
        public int Phase = 1;            // 보스 단계 (체력 50% 아래면 2)
        public int ActionsPerRound = 1;  // 차례 에너지 배수 (보스 2단계 = 2: 에너지 +6). 시험용 EnemyBrain이면 행동 횟수
        public EnemyUnit SummonedBy;     // 보스가 부른 졸개면 그 보스
        public int StolenCoins;           // 야광귀가 훔친 엽전
        public bool Fled;                // 도망침 (쓰러진 것으로 셈, 훔친 돈은 잃음)

        // 손톱 먹은 쥐: 둔갑
        public CharacterDef Disguise;
        public bool Redisguised;
        public List<EnemyActionDef> MimicActions;

        public bool IsBoss => Def.Tier == EnemyTier.Boss;

        public EnemyUnit(int unitId, EnemyDef def, int order, List<EquipmentDef> equipment = null)
            : base(unitId, def.Name,
                   def.MaxHp + EquipStats.Sum(equipment, "max_hp"),
                   def.Speed + EquipStats.Sum(equipment, "speed"),
                   def.Resist.Plus(EquipStats.Sum(equipment, "resist")))
        {
            Def = def; Row = def.Row; Order = order;
            Equipment = equipment ?? new List<EquipmentDef>();
        }

        public override bool IsAlly => false;
    }
}
