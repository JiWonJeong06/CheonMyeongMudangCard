using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>
    /// 버프 · 상태이상 (15_효과_정리.md 2026-12-18 개편 + 캐릭터 전용 효과 13개, 2026-12-19 정지원. 수치는 임시).
    /// 지속 단위는 바퀴. 값은 Unit.FxVal[(int)Fx], 기간이 따로 있는 것은 Unit.FxRounds.
    /// 좋은 효과 · 나쁜 효과는 순서가 아니라 FxInfo.IsNegative 표로 정한다.
    /// </summary>
    public enum Fx
    {
        // ---- 좋은 효과 ----
        Fortify,        // 보강: 방어도가 사라지지 않음 (바퀴)
        Counter,        // 반격: 맞을 때마다 중첩만큼 때린 적에게 돌려줌 (값, 바퀴)
        Regen,          // 재생: 차례 시작에 중첩만큼 회복, 회복할 때마다 1씩
        Bless,          // 축복: 받는 회복 + 중첩, 바퀴마다 1씩
        Lifesteal,      // 흡혈: 체력을 깎은 만큼 회복 (바퀴)
        Taunt,          // 도발: 적이 한 명을 노리는 공격이 나에게 옴 (바퀴)
        Pierce,         // 저항 무시: 내 공격이 상대 저항을 0으로 봄 (바퀴)
        SpeedUp,        // 속도 증가 (값, 기간)
        PhysResistUp,   // 물리 저항 증가 (값 %, 기간 0 = 전투 내내)
        MagicResistUp,  // 마법 저항 증가 (값 %, 기간 0 = 전투 내내)
        StatusResist,   // 상태이상 저항: 종류마다 따로 (Unit.FxImmune). 이 칸은 보이기용 (가장 큰 %)
        Resolve,        // 결의 (박규혁): 받는 피해 - 중첩, 맞을 때마다 1씩
        Moonlight,      // 월광 (신지현): 보호막을 얻을 때 + 중첩, 바퀴마다 1씩
        Mirror,         // 거울 (백진만): 나쁜 효과가 걸리면 건 적에게 되돌림, 중첩 = 횟수
        Flow,           // 흐름 (하영): 1중첩당 주는 피해 +10%, 콤보 성공 때 +1, 콤보 없이 차례를 끝내면 사라짐
        Overcome,       // 이겨 낸 몸 (임훈): 나쁜 효과를 막음, 중첩 = 횟수
        Full,           // 포만 (심여레): 재생이 줄지 않음, 바퀴마다 1씩
        Luck,           // 길운 (이아라): 무작위를 한 번 더 굴려 좋은 쪽, 쓸 때마다 1씩
        Obang,          // 오방 기운 (안동기): 차례 시작에 에너지 +1, 바퀴마다 1씩
        // ---- 나쁜 효과 ----
        Mark,           // 표식: 공격으로 맞을 때 피해 + 중첩, 맞을 때마다 1씩
        Poison,         // 독: 차례 시작에 중첩만큼 피해, 줄 때마다 1씩
        Bind,           // 속박: 속도 0, 맨 마지막에 행동 (바퀴, 겹치면 큰 값)
        AttackSeal,     // 공격 봉인 (바퀴, 겹치면 큰 값)
        HealSeal,       // 회복 봉인 (바퀴, 겹치면 큰 값)
        Weak,           // 약화: 1중첩당 주는 피해 -5%, 최대 10, 바퀴마다 -2
        PhysVuln,       // 물리 취약: 1중첩당 물리 저항 -5% (음수까지), 최대 10, 바퀴마다 -2
        MagicVuln,      // 마법 취약: 1중첩당 마법 저항 -5%
        HealDown,       // 회복 감소: 1중첩당 받는 회복 -5%, 최대 10, 바퀴마다 -2
        Judge,          // 심판: 걸린 적의 낼 카드를 앞에서부터 중첩 수만큼 보여 줌, 바퀴마다 1씩
        SpeedDown,      // 속도 감소 (값, 기간)
        Ledger,         // 명부 (소담희): 걸린 적이 쓰러지면 아군 전체 방어도 + 중첩, 줄지 않음
        Bullseye,       // 과녁 (최환조): 맞을 때 피해 1.5배, 맞을 때마다 1씩
        Venom,          // 이무기 독 (구원): 독이 줄지 않음, 바퀴마다 1씩
        Dazed,          // 넋 나감 (최랑): 다음 공격 피해 -50%, 공격할 때마다 1씩
        Talisman,       // 부적 (한주원): 3중첩이 되면 1바퀴 속박, 그다음 0
    }

    public enum FxKind
    {
        Stack,   // 값 = 중첩. 정해진 때(맞을 때 · 줄 때 …)만 줄어듦
        Fade,    // 값 = 중첩, 바퀴마다 1씩
        Decay,   // 약화 · 취약 · 회복 감소: 값 = 중첩 (최대 10, 바퀴마다 -2)
        Rounds,  // 값 = 남은 바퀴 (겹치면 큰 값)
        Valued,  // 값 = 크기, FxRounds = 남은 바퀴 (0이면 전투 내내)
    }

    public static class FxInfo
    {
        public const int Count = 35;

        /// <summary>「임시」 약화 · 취약 · 회복 감소: 1중첩당 %, 최대 중첩, 바퀴마다 줄어드는 양.</summary>
        public const int DecayPercent = 5, DecayMax = 10, DecayPerRound = 2;

        /// <summary>「임시」 흐름 1중첩당 피해 % · 과녁 배율 % · 넋 나감 피해 % · 부적이 속박으로 바뀌는 중첩.</summary>
        public const int FlowPercent = 10, BullseyePercent = 150, DazedPercent = 50, TalismanBind = 3;

        static readonly string[] keys =
        {
            "fortify", "counter", "regen", "bless", "lifesteal", "taunt", "pierce", "speed_up", "phys_resist_up", "magic_resist_up",
            "status_resist", "resolve", "moonlight", "mirror", "flow", "overcome", "full", "luck", "obang",
            "mark", "poison", "bind", "attack_seal", "heal_seal", "weak", "phys_vuln", "magic_vuln", "heal_down", "judge",
            "speed_down", "ledger", "bullseye", "venom", "dazed", "talisman",
        };

        static Dictionary<string, Fx> byKey;

        /// <summary>효과식 · 글자 열쇠에 쓰는 이름 (예: mark).</summary>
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

        /// <summary>나쁜 효과(상태이상 · 디버프)인지.</summary>
        public static bool IsNegative(Fx f) => f >= Fx.Mark;

        public static FxKind Kind(Fx f)
        {
            switch (f)
            {
                case Fx.Regen: case Fx.Resolve: case Fx.Mirror: case Fx.Flow: case Fx.Overcome: case Fx.Luck:
                case Fx.Mark: case Fx.Poison: case Fx.Ledger: case Fx.Bullseye: case Fx.Dazed: case Fx.Talisman:
                    return FxKind.Stack;
                case Fx.Bless: case Fx.Moonlight: case Fx.Full: case Fx.Obang: case Fx.Judge: case Fx.Venom:
                    return FxKind.Fade;
                case Fx.Weak: case Fx.PhysVuln: case Fx.MagicVuln: case Fx.HealDown:
                    return FxKind.Decay;
                case Fx.Counter: case Fx.SpeedUp: case Fx.SpeedDown: case Fx.PhysResistUp: case Fx.MagicResistUp: case Fx.StatusResist:
                    return FxKind.Valued;
                default: return FxKind.Rounds;
            }
        }
    }
}
