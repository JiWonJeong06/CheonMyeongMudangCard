using System.Collections.Generic;

namespace Mudang.Core.Data
{
    /// <summary>
    /// 카드 「효과식」 한 조각. 예: "dmg:N:7" → Op = dmg, Args = [N, 7].
    /// N · M은 카드의 N · M 칸 값으로 바뀐다.
    /// 효과식은 " ; "로 이어 쓰고, 앞에서부터 차례로 처리한다.
    /// x2_if_... · ramp_per_hit 같은 「조건」 조각은 바로 앞 조각에 붙는다.
    /// 「op@대상」으로 그 조각만 대상을 바꿀 수 있다 (예: shield@allies:8 = 아군 전체 보호막 8). EffectScript.Scopes 참고.
    /// </summary>
    public sealed class EffectStep
    {
        public string Op { get; }
        /// <summary>이 조각만의 대상 (null = 카드 대상). EffectScript.Scopes 중 하나.</summary>
        public string Scope { get; }
        public IReadOnlyList<string> Args { get; }

        public EffectStep(string op, IReadOnlyList<string> args, string scope = null) { Op = op; Args = args; Scope = scope; }

        public int Int(int index, int? n, int? m)
        {
            var a = Args[index];
            if (a == "N") return n ?? 0;
            if (a == "M") return m ?? 0;
            return int.Parse(a);
        }

        public override string ToString() => (Scope == null ? Op : Op + "@" + Scope) + (Args.Count == 0 ? "" : ":" + string.Join(":", Args));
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
                // 피해 (대상 = 카드 대상 적)
                { "dmg", (1, 2) },                    // 피해 N [, 횟수]
                { "dmg_chance", (2, 2) },             // 피해 N, 횟수 확률표 (예: 3=55/4=30/5=15)
                { "dmg_equal_block", (0, 0) },        // 지금 내 방어도만큼 피해
                { "chain_on_kill", (2, 2) },          // 쓰러뜨리면 다른 적에게 피해 N, 최대 횟수
                // 피해 · 방어도에 붙는 조건 (바로 앞 조각에)
                { "x2_if_third_attack", (0, 0) },
                { "x2_if_elite_or_boss", (0, 0) },
                { "x2_if_self_hp_half", (0, 0) },
                { "x2_if_attacked_this_turn", (0, 0) },
                { "x2_if_target_full_hp", (0, 0) },
                { "x2_if_debuffed", (0, 0) },         // 대상에게 나쁜 효과가 있으면 2배
                { "ramp_per_hit", (1, 1) },           // 맞힐 때마다 피해 +M
                { "gain_block_from_hp", (0, 0) },     // 깎은 체력만큼 방어도
                { "heal_from_hp", (0, 0) },           // 깎은 체력만큼 회복
                { "heal_from_hit", (0, 0) },          // 방어도에 막힌 것까지 회복
                { "lifesteal_hit", (0, 0) },          // 흡혈: 이 피해로 깎은 체력만큼 회복
                { "pierce_hit", (0, 0) },             // 저항 무시: 이 피해는 저항을 0으로
                { "fx_on_hit", (2, 3) },              // 맞힐 때마다 효과 (fx_on_hit:talisman:1)
                { "need_combo", (0, 0) },             // 이번 차례에 콤보를 성공해야 쓸 수 있음
                // 흐름
                { "if", (1, 1) },                     // 조건이 맞을 때만 다음 조각: kill · self_hp_half · third_attack · combo
                { "pick", (2, 2) },                   // 다음 M조각 중 무작위 K개 (pick:K:M). 길운이면 두 번 굴려 앞쪽
                // 방어
                { "block", (1, 1) },                  // 대상에게 방어도
                { "block_self", (1, 1) },
                { "block_self_per_enemy", (1, 1) },   // 살아 있는 적 1명당 방어도 N
                { "shield", (1, 1) },                 // 대상에게 보호막
                { "shield_self", (1, 1) },
                { "share_shield", (0, 0) },           // 내 보호막을 아군에게 방어도로 나눔
                { "on_kill_block_self", (1, 1) },
                { "on_kill_energy_self", (1, 1) },
                // 회복 · 부활
                { "heal", (1, 1) },
                { "heal_self_per_kill", (0, 0) },
                { "regen", (1, 1) },                  // 재생 N (= fx:regen:N)
                { "revive", (1, 1) },                 // 최대 체력의 N%로 부활
                // 카드 · 에너지
                { "draw", (1, 1) },                   // 대상이 뽑음
                { "draw_self", (1, 1) },
                { "discard_self", (1, 1) },
                { "energy_self", (1, 1) },
                { "energy_next_turn", (1, 1) },
                { "next_attack_cost_down_self", (1, 1) },
                { "next_attack_dmg_up_self", (1, 1) },
                // 공격력 · 마법력 (카드로 얻으면 받은 캐릭터의 차례가 끝날 때까지)
                { "power", (1, 1) },                  // 대상 유형에 맞춰 공격력 또는 마법력
                { "power_self", (1, 1) },
                { "power_on_attack_self", (1, 1) },
                { "dmg_bonus_chosen_back_self", (1, 1) },
                // 버프 · 상태이상 (StatusDefs.cs 이름): fx:mark:N[:바퀴]
                { "fx", (2, 3) },                     // 카드 대상에게 (적 대상 카드면 적, 아니면 아군)
                { "fx_self", (2, 3) },
                { "fx_allies", (2, 3) },              // 살아 있는 아군 전체
                { "fx_enemies", (2, 3) },             // 살아 있는 적 전체
                { "fx_scatter", (3, 3) },             // 무작위 적에게 효과 N을 M번 (매번 새로 고름)
                { "immune", (2, 3) },                 // 상태이상 저항: immune:종류(또는 all):%[:바퀴]
                { "resist_up", (1, 2) },              // 물리 · 마법 저항 +N% [바퀴]
                { "cleanse", (0, 1) },                // 정화: 값 없음 = 전부, N = N개
                { "cleanse_fx", (1, 1) },             // 정화: 그 종류만
                { "dispel", (0, 1) },                 // 버프 삭제: 값 없음 = 전부, N = N개
                { "dispel_fx", (1, 1) },              // 버프 삭제: 그 종류만 (block · shield도)
                { "strip_fortify_enemies", (0, 0) },  // 적 전체 보강 삭제
                { "break", (1, 1) },                  // 파훼: 적이 이번에 낼 카드 앞에서부터 N장 없앰
                // 기타
                { "fortune", (2, 2) },                // 오늘의 운세: 공격력/마법력 +N · 2장 뽑기 · 방어도 M
            };

        /// <summary>「op@대상」에 쓸 수 있는 대상.</summary>
        public static readonly HashSet<string> Scopes = new HashSet<string>
        {
            "self",        // 나
            "ally",        // 카드가 고른 아군 (아니면 나)
            "allies",      // 살아 있는 아군 전체
            "others",      // 나를 뺀 살아 있는 아군
            "random_ally", // 무작위 아군 1명
            "downed",      // 쓰러진 아군 전체
            "target",      // 카드가 고른 적
            "enemies",     // 살아 있는 적 전체
            "front",       // 선두 적
            "back",        // 후방 적
        };

        /// <summary>「if」 조건.</summary>
        public static readonly HashSet<string> Conditions = new HashSet<string> { "kill", "self_hp_half", "third_attack", "combo" };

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
                { "resist", (1, 1) },            // 물리 · 마법 저항 +N%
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
                string scope = null;
                int at = op.IndexOf('@');
                if (at >= 0)
                {
                    scope = op.Substring(at + 1).Trim();
                    op = op.Substring(0, at).Trim();
                    if (!Scopes.Contains(scope)) { errors.Add($"{where}: 모르는 대상 「@{scope}」"); continue; }
                }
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
                bool fxOp = op == "fx" || op.StartsWith("fx_") || op == "cleanse_fx" || op == "immune";
                if (fxOp && !FxInfo.TryParse(args[0], out _) && !(op == "immune" && args[0] == "all"))
                {
                    errors.Add($"{where}: 모르는 버프 · 상태이상 「{args[0]}」");
                    continue;
                }
                if (op == "dispel_fx" && args[0] != "block" && args[0] != "shield" && !FxInfo.TryParse(args[0], out _))
                {
                    errors.Add($"{where}: 모르는 좋은 효과 「{args[0]}」");
                    continue;
                }
                if (op == "if" && !Conditions.Contains(args[0]))
                {
                    errors.Add($"{where}: 모르는 조건 「{args[0]}」");
                    continue;
                }
                for (int i = 0; i < args.Count; i++)
                {
                    if (op == "dmg_chance" && i == 1) continue; // 확률표는 글자 그대로
                    if ((fxOp || op == "dispel_fx" || op == "if") && i == 0) continue; // 효과 이름 · 조건
                    var a = args[i];
                    if (a == "N" && n == null) errors.Add($"{where}: 효과식에 N이 있는데 N 칸이 비어 있음");
                    else if (a == "M" && m == null) errors.Add($"{where}: 효과식에 M이 있는데 M 칸이 비어 있음");
                    else if (a != "N" && a != "M" && !int.TryParse(a, out _))
                        errors.Add($"{where}: 「{op}」의 값 「{a}」이 숫자가 아님");
                }
                steps.Add(new EffectStep(op, args, scope));
            }
            return steps;
        }
    }
}
