using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>
    /// 버프 · 상태이상 (15_효과_정리.md, 2026-12-16 정지원 「일단 다 이렇게」 = 전체 임시).
    /// 지속 단위는 바퀴. 값은 Unit.FxVal[(int)Fx], 기간이 따로 있는 것은 Unit.FxRounds.
    /// </summary>
    public enum Fx
    {
        // ---- 좋은 효과 ----
        Fortify,       // 보강: 방어도가 사라지지 않음 (바퀴)
        Reflect,       // 반격: 맞은 피해의 50%를 되받아침 (바퀴)
        Lifesteal,     // 흡혈: 체력을 깎은 만큼 회복 (바퀴)
        Pierce,        // 저항 무시: 내 공격이 상대 저항을 0으로 봄 (바퀴)
        Guard,         // 대신 맞기: 아군을 향한 적의 공격을 모두 대신 맞음 (바퀴)
        SpeedUp,       // 속도 증가 (값, 기간)
        ResistUp,      // 저항 증가: 저항 4종 +값% (값, 기간 0 = 전투 내내)
        StatusResist,  // 상태이상 저항: 나쁜 효과에 걸리지 않을 확률 % (값, 기간)
        // ---- 나쁜 효과 ----
        Bleed,         // 출혈: 공격할 때 중첩만큼 피해, 1씩 줄어듦
        Poison,        // 독: 차례 시작에 중첩만큼 피해, 1씩 줄어듦
        Burn,          // 화상: 차례 끝에 중첩만큼 피해, 1씩 줄어듦
        Stun,          // 기절: 속도 0, 맨 마지막에 행동 (바퀴, 겹치면 큰 값)
        AttackSeal,    // 공격 봉인: 공격 카드 · 공격 행동 못 함 (바퀴, 겹치면 큰 값)
        HealSeal,      // 회복 봉인: 회복 · 재생 카드 못 씀 (바퀴, 겹치면 큰 값)
        Weak,          // 약화: 1중첩당 주는 피해 -5%, 최대 10, 바퀴마다 -2
        Vulnerable,    // 취약: 1중첩당 저항 4종 -5% (음수까지), 최대 10, 바퀴마다 -2
        HealDown,      // 회복 감소: 1중첩당 받는 회복 -5%, 최대 10, 바퀴마다 -2
        SpeedDown,     // 속도 감소 (값, 기간)
        MagicExposed,  // 마법 저항 무시당함: 이 대상이 받는 마법 피해는 저항 0 (바퀴) — 최랑 궁극기
        Contract,      // 계약: 계약한 쪽(ContractOwner)이 때리면 흡혈 (바퀴) — 구영혁 궁극기
    }

    public enum FxKind
    {
        Stack,   // 출혈 · 독 · 화상: 값 = 중첩 (피해를 줄 때마다 1씩)
        Decay,   // 약화 · 취약 · 회복 감소: 값 = 중첩 (최대 10, 바퀴마다 -2)
        Rounds,  // 값 = 남은 바퀴 (겹치면 큰 값)
        Valued,  // 값 = 크기, FxRounds = 남은 바퀴 (0이면 전투 내내)
    }

    public static class FxInfo
    {
        public const int Count = 20;

        /// <summary>「임시」 약화 · 취약 · 회복 감소: 1중첩당 %, 최대 중첩, 바퀴마다 줄어드는 양 (15번 문서 수치 임시).</summary>
        public const int DecayPercent = 5, DecayMax = 10, DecayPerRound = 2;

        /// <summary>「임시」 반격 비율 %.</summary>
        public const int ReflectPercent = 50;

        static readonly string[] keys =
        {
            "fortify", "reflect", "lifesteal", "pierce", "guard", "speed_up", "resist_up", "status_resist",
            "bleed", "poison", "burn", "stun", "attack_seal", "heal_seal", "weak", "vulnerable", "heal_down",
            "speed_down", "magic_exposed", "contract",
        };

        static Dictionary<string, Fx> byKey;

        /// <summary>효과식 · 글자 열쇠에 쓰는 이름 (예: bleed).</summary>
        public static string Key(Fx f) => keys[(int)f];

        public static bool TryParse(string key, out Fx f)
        {
            if (byKey == null)
            {
                byKey = new Dictionary<string, Fx>();
                for (int i = 0; i < keys.Length; i++) byKey[keys[i]] = (Fx)i;
            }
            return byKey.TryGetValue(key, out f);
        }

        /// <summary>나쁜 효과(부정한 효과)인지.</summary>
        public static bool IsNegative(Fx f) => f >= Fx.Bleed;

        public static FxKind Kind(Fx f)
        {
            switch (f)
            {
                case Fx.Bleed: case Fx.Poison: case Fx.Burn: return FxKind.Stack;
                case Fx.Weak: case Fx.Vulnerable: case Fx.HealDown: return FxKind.Decay;
                case Fx.SpeedUp: case Fx.SpeedDown: case Fx.ResistUp: case Fx.StatusResist: return FxKind.Valued;
                default: return FxKind.Rounds;
            }
        }
    }
}
