using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>
    /// 카드 「효과식」 한 조각. 예: "dmg:N:7" → Op = dmg, Args = [N, 7].
    /// N · M은 카드의 N · M 칸 값으로 바뀐다.
    /// 효과식은 " ; "로 이어 쓰고, 앞에서부터 차례로 처리한다.
    /// x2_if_... · ramp_per_hit 같은 「조건」 조각은 바로 앞 조각에 붙는다.
    /// </summary>
    public sealed class EffectStep
    {
        public string Op { get; }
        public IReadOnlyList<string> Args { get; }

        public EffectStep(string op, IReadOnlyList<string> args) { Op = op; Args = args; }

        public int Int(int index, int? n, int? m)
        {
            var a = Args[index];
            if (a == "N") return n ?? 0;
            if (a == "M") return m ?? 0;
            return int.Parse(a);
        }

        public override string ToString() => Args.Count == 0 ? Op : Op + ":" + string.Join(":", Args);
    }

    public static class EffectScript
    {
        /// <summary>
        /// 알고 있는 조각 이름과 필요한 값 개수(최소, 최대).
        /// 실제 동작은 2단계(전투 계산부)에서 만든다.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, (int min, int max)> KnownOps =
            new Dictionary<string, (int, int)>
            {
                { "none", (0, 0) },
                // 피해
                { "dmg", (1, 2) },                    // 피해 N [, 횟수]
                { "dmg_chance", (2, 2) },             // 피해 N, 횟수 확률표 (예: 3=55/4=30/5=15)
                { "dmg_equal_block", (0, 0) },        // 지금 내 방어도만큼 피해
                { "chain_on_kill", (2, 2) },          // 쓰러뜨리면 다른 적에게 피해 N, 최대 횟수
                // 피해에 붙는 조건
                { "x2_if_third_attack", (0, 0) },
                { "x2_if_elite_or_boss", (0, 0) },
                { "x2_if_self_hp_half", (0, 0) },
                { "x2_if_attacked_this_turn", (0, 0) },
                { "x2_if_target_full_hp", (0, 0) },
                { "ramp_per_hit", (1, 1) },           // 맞힐 때마다 피해 +M
                { "gain_block_from_hp", (0, 0) },     // 깎은 체력만큼 방어도 (소담희 궁극기)
                { "heal_from_hp", (0, 0) },           // 깎은 체력만큼 회복 (임훈 궁극기)
                { "heal_from_hit", (0, 0) },          // 방어도에 막힌 것까지 회복 (임훈 궁극기 신내림 2)
                { "need_combo", (0, 0) },             // 이번 차례에 콤보를 성공해야 쓸 수 있음 (하영 궁극기)
                // 방어
                { "block", (1, 1) },                  // 대상에게 방어도
                { "block_self", (1, 1) },
                { "shield", (1, 1) },                 // 대상에게 보호막
                { "shield_self", (1, 1) },
                { "share_shield", (0, 0) },           // 내 보호막을 아군에게 방어도로 나눔
                { "on_kill_block_self", (1, 1) },
                { "on_kill_energy_self", (1, 1) },    // 이 카드로 쓰러뜨리면 에너지 +N (강화 카드)
                { "undying_self", (0, 0) },           // 이번 턴 체력이 1 아래로 안 떨어짐
                { "counter_self", (1, 1) },           // 이번 턴 공격받을 때마다 반격
                { "cover", (0, 0) },                  // 대상을 노린 공격을 대신 받음
                // 회복 · 부활
                { "heal", (1, 1) },
                { "heal_self_per_kill", (0, 0) },
                { "regen", (1, 1) },                  // 지속: 자기 턴 시작마다 회복
                { "revive", (1, 1) },                 // 최대 체력의 N%로 부활
                // 카드 · 에너지
                { "draw", (1, 1) },                   // 대상이 뽑음
                { "draw_self", (1, 1) },
                { "discard_self", (1, 1) },
                { "energy_self", (1, 1) },
                { "energy_next_turn", (1, 1) },
                { "next_attack_cost_down_self", (1, 1) },
                { "next_attack_dmg_up_self", (1, 1) },
                // 공격력 · 마법력
                { "power", (1, 1) },                  // 대상 유형에 맞춰 공격력 또는 마법력
                { "power_self", (1, 1) },
                { "power_on_attack_self", (1, 1) },   // 지속: 공격 카드를 쓸 때마다
                { "dmg_bonus_chosen_back_self", (1, 1) }, // 지속: 지정 · 후방 공격 피해 +N
                // 버프 · 상태이상 (StatusDefs.cs 이름): fx:bleed:N[:바퀴]
                { "fx", (2, 3) },                     // 카드 대상에게 (적 대상 카드면 적, 아니면 아군)
                { "fx_self", (2, 3) },
                { "fx_allies", (2, 3) },              // 살아 있는 아군 전체
                { "fx_enemies", (2, 3) },             // 살아 있는 적 전체
                { "cleanse", (0, 0) },                // 카드 대상 아군의 부정한 효과 전부 제거
                { "dispel", (0, 0) },                 // 카드 대상 적의 좋은 효과 1개 제거
                { "strip_fortify_enemies", (0, 0) },  // 적 전체 보강 제거
                // 기타
                { "fortune", (2, 2) },                // 오늘의 운세: 공격력/마법력 +N · 2장 뽑기 · 방어도 M
            };

        /// <summary>적 행동(enemy_actions.csv)에 쓰는 조각과 값 개수.</summary>
        public static readonly IReadOnlyDictionary<string, (int min, int max)> EnemyOps =
            new Dictionary<string, (int, int)>
            {
                { "dmg", (1, 2) },              // 대상에게 피해 N [, 횟수]
                { "strip_block", (0, 0) },      // 대상의 방어도 · 보호막을 모두 없앰
                { "drain_energy", (1, 1) },     // 대상 아군의 다음 차례 에너지 -N
                { "steal_gold", (1, 1) },       // 돈 N을 훔침 (도망치면 잃음, 쓰러뜨리면 돌려받음)
                { "flee", (0, 0) },             // 도망침 (훔친 돈이 있을 때만)
                { "block_self", (1, 1) },
                { "shield_self", (1, 1) },
                { "power_self", (1, 1) },       // 자기 공격 유형에 맞춰 공격력 또는 마법력
                { "heal_self", (1, 1) },
                { "undying_self", (0, 0) },
                { "block_allies", (1, 1) },     // 동료 적 전체 (자신 포함)
                { "shield_allies", (1, 1) },
                { "power_allies", (1, 1) },
                { "heal_allies", (1, 1) },
                { "heal_lowest_ally", (1, 1) }, // 체력 비율이 가장 낮은 동료 적
                { "revive_ally", (1, 1) },      // 쓰러진 동료 적 1마리를 최대 체력 N%로 부활
                { "summon", (2, 2) },           // 원귀 일반 적을 N~M마리 부름 (적은 최대 4마리)
                { "mimic", (0, 0) },            // 손톱 먹은 쥐: 둔갑한 캐릭터의 고유 카드를 따라 씀
                { "fx", (2, 3) },               // 대상 아군에게 버프 · 상태이상 (fx:bleed:N[:바퀴])
                { "fx_self", (2, 3) },
                { "fx_foes", (2, 3) },          // 동료 적 전체 (자신 포함)
            };

        /// <summary>장비(equipment.csv)에 쓰는 조각과 값 개수. 모두 그 장비를 낀 캐릭터에게.</summary>
        public static readonly IReadOnlyDictionary<string, (int min, int max)> EquipOps =
            new Dictionary<string, (int, int)>
            {
                { "max_hp", (1, 1) },            // 최대 체력 +N (얻을 때 체력도 +N)
                { "speed", (1, 1) },
                { "resist", (1, 1) },            // 저항 4종 +N%
                { "power", (1, 1) },             // 전투 시작에 공격력 · 마법력 +N (캐릭터 공격 유형에 맞춰)
                { "shield_start", (1, 1) },      // 전투 시작에 보호막 N
                { "energy_start", (1, 1) },      // 첫 차례 에너지 +N
                { "draw_start", (1, 1) },        // 첫 차례 N장 더 뽑기
                { "first_attack_up", (1, 1) },   // 첫 차례 첫 공격 카드 피해 +N
                { "heal_after_battle", (1, 1) }, // 전투에서 이기면 체력 N 회복
            };

        /// <summary>글자로 된 효과식을 조각 목록으로 바꾼다. 잘못된 곳은 errors에 적는다.</summary>
        public static List<EffectStep> Parse(string script, int? n, int? m, List<string> errors, string where) =>
            Parse(script, n, m, errors, where, KnownOps);

        public static List<EffectStep> Parse(string script, int? n, int? m, List<string> errors, string where,
            IReadOnlyDictionary<string, (int min, int max)> knownOps)
        {
            var steps = new List<EffectStep>();
            if (string.IsNullOrWhiteSpace(script))
            {
                errors.Add($"{where}: 효과식이 비어 있음 (효과가 없으면 none)");
                return steps;
            }

            foreach (var raw in script.Split(';'))
            {
                var part = raw.Trim();
                if (part.Length == 0) continue;
                var bits = part.Split(':');
                var op = bits[0].Trim();
                var args = new List<string>();
                for (int i = 1; i < bits.Length; i++) args.Add(bits[i].Trim());

                if (!knownOps.TryGetValue(op, out var count))
                {
                    errors.Add($"{where}: 모르는 효과 「{op}」");
                    continue;
                }
                if (args.Count < count.min || args.Count > count.max)
                {
                    errors.Add($"{where}: 「{op}」에는 값이 {count.min}~{count.max}개 필요한데 {args.Count}개");
                    continue;
                }
                bool fxOp = op == "fx" || op.StartsWith("fx_");
                if (fxOp && !FxInfo.TryParse(args[0], out _))
                {
                    errors.Add($"{where}: 모르는 버프 · 상태이상 「{args[0]}」");
                    continue;
                }
                for (int i = 0; i < args.Count; i++)
                {
                    if (op == "dmg_chance" && i == 1) continue; // 확률표는 글자 그대로
                    if (fxOp && i == 0) continue;               // 효과 이름
                    var a = args[i];
                    if (a == "N" && n == null) errors.Add($"{where}: 효과식에 N이 있는데 N 칸이 비어 있음");
                    else if (a == "M" && m == null) errors.Add($"{where}: 효과식에 M이 있는데 M 칸이 비어 있음");
                    else if (a != "N" && a != "M" && !int.TryParse(a, out _))
                        errors.Add($"{where}: 「{op}」의 값 「{a}」이 숫자가 아님");
                }
                steps.Add(new EffectStep(op, args));
            }
            return steps;
        }
    }
}
