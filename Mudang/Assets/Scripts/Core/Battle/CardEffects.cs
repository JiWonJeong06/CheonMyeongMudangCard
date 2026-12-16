using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>카드 효과식(cards.csv 「효과식」 칸)을 실제로 처리한다.</summary>
    public sealed partial class Battle
    {
        sealed class CardContext
        {
            public AllyUnit Actor;
            public CardDef Def;
            public Unit Chosen;
            public HashSet<int> AttackedBeforeThisCard;
            public bool KilledAny;   // 바로 앞 피해 조각으로 적을 쓰러뜨렸는지
            public Unit RandomPick;  // 「무작위」 카드: 카드를 낼 때 한 번 고른 적 1명 (2026-12-16 정지원: 여러 번 때려도 그 적에게만)
        }

        static bool IsModifier(string op) =>
            op.StartsWith("x2_if_") || op == "ramp_per_hit" || op == "gain_block_from_hp" || op == "heal_from_hp" || op == "heal_from_hit";

        void ResolveCard(AllyUnit actor, CardInstance card, Unit chosen)
        {
            var ctx = new CardContext
            {
                Actor = actor, Def = card.Def, Chosen = chosen,
                AttackedBeforeThisCard = new HashSet<int>(actor.EnemiesAttackedThisTurn),
            };
            var steps = card.Def.Effects;
            for (int i = 0; i < steps.Count; i++)
            {
                if (IsModifier(steps[i].Op)) continue;
                var mods = new List<EffectStep>();
                for (int j = i + 1; j < steps.Count && IsModifier(steps[j].Op); j++) mods.Add(steps[j]);
                var watch = WatchStats();
                RunStep(ctx, steps[i], mods);
                EmitStatChanges(watch);
                if (State != BattleState.Running) return;
            }
        }

        int Val(CardContext ctx, EffectStep s, int index) => s.Int(index, ctx.Def.N, ctx.Def.M);

        void RunStep(CardContext ctx, EffectStep s, List<EffectStep> mods)
        {
            var a = ctx.Actor;
            switch (s.Op)
            {
                case "none": break;
                case "need_combo": break; // 쓸 수 있는지는 PlayCard에서 확인

                // ---- 피해 ----
                case "dmg":
                    DamageStep(ctx, Scale(Val(ctx, s, 0)), s.Args.Count > 1 ? Val(ctx, s, 1) : 1, mods);
                    break;
                case "dmg_chance":
                    DamageStep(ctx, Scale(Val(ctx, s, 0)), RollHits(s.Args[1]), mods);
                    break;
                case "dmg_equal_block":
                    DamageStep(ctx, a.Block, 1, mods);
                    break;
                case "chain_on_kill":
                {
                    int dmg = Val(ctx, s, 0), max = Val(ctx, s, 1);
                    bool killed = ctx.KilledAny;
                    for (int n = 0; n < max && killed; n++)
                    {
                        var alive = LivingEnemies();
                        if (alive.Count == 0) break;
                        var t = Rng.Pick(alive);
                        killed = DealDamage(a, t, dmg + a.PowerFor(a.Kind), a.Range, a.Kind).Killed;
                    }
                    break;
                }

                // ---- 방어 ----
                case "block":
                    foreach (var t in AllyTargets(ctx)) t.Block += Doubled(ctx, Scale(Val(ctx, s, 0)), mods, t);
                    break;
                case "block_self":
                    a.Block += Doubled(ctx, Scale(Val(ctx, s, 0)), mods, a);
                    break;
                case "shield":
                    foreach (var t in AllyTargets(ctx)) t.Shield += Scale(Val(ctx, s, 0));
                    break;
                case "shield_self":
                    a.Shield += Scale(Val(ctx, s, 0));
                    break;
                case "share_shield":
                    ShareShield(a);
                    break;
                case "on_kill_block_self":
                    if (ctx.KilledAny) a.Block += Val(ctx, s, 0);
                    break;
                case "on_kill_energy_self":
                    if (ctx.KilledAny) a.Energy = System.Math.Min(a.Def.EnergyMax, a.Energy + Val(ctx, s, 0));
                    break;
                case "undying_self":
                    a.Undying = true;
                    break;
                case "counter_self":
                    a.Counter += Val(ctx, s, 0);
                    break;
                case "cover":
                    foreach (var t in AllyTargets(ctx)) if (t != a) t.CoveredBy = a;
                    break;

                // ---- 회복 · 부활 ----
                case "heal":
                    foreach (var t in AllyTargets(ctx)) Heal(t, Scale(Val(ctx, s, 0)));
                    break;
                case "heal_self_per_kill":
                    Heal(a, a.KillsThisBattle);
                    break;
                case "regen":
                    foreach (var t in AllyTargets(ctx)) ((AllyUnit)t).Regen += Val(ctx, s, 0);
                    break;
                case "revive":
                    foreach (var t in AllyTargets(ctx)) Revive(t, Val(ctx, s, 0));
                    break;

                // ---- 카드 · 에너지 ----
                case "draw":
                    foreach (var t in AllyTargets(ctx)) Draw((AllyUnit)t, Val(ctx, s, 0));
                    break;
                case "draw_self":
                    Draw(a, Val(ctx, s, 0));
                    break;
                case "discard_self":
                    PendingDiscard += Val(ctx, s, 0);
                    break;
                case "energy_self":
                    a.Energy = Math.Min(a.Def.EnergyMax, a.Energy + Val(ctx, s, 0));
                    break;
                case "energy_next_turn":
                    foreach (var t in AllyTargets(ctx)) ((AllyUnit)t).PendingEnergy += Val(ctx, s, 0);
                    break;
                case "next_attack_cost_down_self":
                    a.NextAttackCostDown += Val(ctx, s, 0);
                    break;
                case "next_attack_dmg_up_self":
                    a.NextAttackDamageUp += Val(ctx, s, 0);
                    break;

                // ---- 공격력 · 마법력 ----
                case "power":
                    foreach (var t in AllyTargets(ctx)) t.AddPower(((AllyUnit)t).Kind, Val(ctx, s, 0));
                    break;
                case "power_self":
                    a.AddPower(a.Kind, Val(ctx, s, 0));
                    break;
                case "power_on_attack_self":
                    a.PowerOnAttack += Val(ctx, s, 0);
                    break;
                case "dmg_bonus_chosen_back_self":
                    a.ChosenBackBonus += Val(ctx, s, 0);
                    break;

                // ---- 버프 · 상태이상 ----
                case "fx":
                case "fx_self":
                case "fx_allies":
                case "fx_enemies":
                {
                    FxInfo.TryParse(s.Args[0], out var f);
                    int v = Val(ctx, s, 1), r = s.Args.Count > 2 ? Val(ctx, s, 2) : 0;
                    List<Unit> list =
                        s.Op == "fx_self" ? new List<Unit> { a } :
                        s.Op == "fx_allies" ? Allies.Where(x => x.Alive).Cast<Unit>().ToList() :
                        s.Op == "fx_enemies" ? LivingEnemies() :
                        TargetsEnemies(ctx.Def.Target) ? EnemyTargets(ctx) : AllyTargets(ctx);
                    foreach (var t in list) ApplyFx(t, f, v, r, a);
                    break;
                }
                case "cleanse":
                    foreach (var t in AllyTargets(ctx)) Cleanse(t);
                    break;
                case "dispel":
                    foreach (var t in EnemyTargets(ctx)) DispelOne(t);
                    break;
                case "strip_fortify_enemies":
                    foreach (var t in LivingEnemies()) ClearFx(t, Fx.Fortify);
                    break;

                // ---- 기타 ----
                case "fortune":
                    Fortune(ctx, Val(ctx, s, 0), Val(ctx, s, 1));
                    break;

                default:
                    throw new InvalidOperationException($"효과 「{s.Op}」의 동작이 아직 없음");
            }
        }

        // ---------- 피해 ----------

        void DamageStep(CardContext ctx, int baseDamage, int hits, List<EffectStep> mods)
        {
            var a = ctx.Actor;
            ctx.KilledAny = false;
            int ramp = mods.Where(m => m.Op == "ramp_per_hit").Sum(m => Val(ctx, m, 0));
            int flatBonus = a.PowerFor(a.Kind) + a.NextAttackDamageUp
                            + (ctx.Def.Target == CardTarget.Chosen || ctx.Def.Target == CardTarget.Back ? a.ChosenBackBonus : 0);

            void Hit(Unit t, int hitIndex)
            {
                int raw = Doubled(ctx, baseDamage + ramp * hitIndex + flatBonus, mods, t);
                var r = DealDamage(a, t, raw, a.Range, a.Kind);
                a.EnemiesAttackedThisTurn.Add(t.UnitId);
                if (r.Killed) ctx.KilledAny = true;
                foreach (var m in mods)
                {
                    if (m.Op == "gain_block_from_hp" && r.HpLost > 0) a.Block += r.HpLost;           // 막힌 양은 방어도로 안 바뀜
                    if (m.Op == "heal_from_hp" && r.HpLost > 0) Heal(a, r.HpLost);
                    if (m.Op == "heal_from_hit" && r.HpLost + r.Blocked > 0) Heal(a, r.HpLost + r.Blocked);
                }
            }

            // 무작위 여러 번도 고른 적 1명에게만, 쓰러지면 남은 타격은 버림 (2026-12-16 정지원)
            foreach (var t in EnemyTargets(ctx))
                for (int h = 0; h < hits && t.Alive; h++) Hit(t, h);
        }

        /// <summary>「2배」 조건을 모두 확인해 값을 늘린다. 조건 하나마다 ×2.</summary>
        int Doubled(CardContext ctx, int value, List<EffectStep> mods, Unit target)
        {
            var a = ctx.Actor;
            foreach (var m in mods)
            {
                bool on = m.Op switch
                {
                    "x2_if_third_attack" => a.AttacksPlayedThisTurn == 3,
                    "x2_if_elite_or_boss" => target is EnemyUnit e && e.Def.Tier != EnemyTier.Normal,
                    "x2_if_attacked_this_turn" => ctx.AttackedBeforeThisCard.Contains(target.UnitId),
                    "x2_if_target_full_hp" => target.Hp == target.MaxHp,
                    "x2_if_self_hp_half" => a.Hp * 2 <= a.MaxHp,
                    _ => false,
                };
                if (on) value *= 2;
            }
            return value;
        }

        int RollHits(string table)
        {
            // 예: "3=55/4=30/5=15" → 55% 3번, 30% 4번, 15% 5번
            int roll = Rng.Next(100), sum = 0, last = 1;
            foreach (var part in table.Split('/'))
            {
                var kv = part.Split('=');
                last = int.Parse(kv[0]);
                sum += int.Parse(kv[1]);
                if (roll < sum) return last;
            }
            return last;
        }

        // ---------- 대상 ----------

        static bool TargetsEnemies(CardTarget t) =>
            t == CardTarget.Front || t == CardTarget.Back || t == CardTarget.Chosen || t == CardTarget.AllEnemies || t == CardTarget.Random
            || t == CardTarget.StrongestEnemy;

        /// <summary>「가장 강한」: 공격력·마법력 → 최대 체력 → 현재 체력 → 무작위 (16번 요약 3).</summary>
        Unit Strongest(List<Unit> list)
        {
            int Power(Unit u) => Math.Max(u.AttackPower, u.SpellPower);
            int best = list.Max(Power);
            var top = list.Where(u => Power(u) == best).ToList();
            int maxHp = top.Max(u => u.MaxHp);
            top = top.Where(u => u.MaxHp == maxHp).ToList();
            int hp = top.Max(u => u.Hp);
            top = top.Where(u => u.Hp == hp).ToList();
            return top.Count == 1 ? top[0] : Rng.Pick(top);
        }

        /// <summary>살아 있는 적, 앞줄 → 뒷줄 → 나온 순서.</summary>
        public List<Unit> LivingEnemies() =>
            Enemies.Where(e => e.Alive)
                .OrderBy(e => e.Row == EnemyRow.Front ? 0 : 1).ThenBy(e => e.Order)
                .Cast<Unit>().ToList();

        List<Unit> EnemyTargets(CardContext ctx)
        {
            var alive = LivingEnemies();
            if (alive.Count == 0) return alive;
            switch (ctx.Def.Target)
            {
                case CardTarget.Front: return new List<Unit> { alive[0] };              // 선두: 살아 있는 가장 앞
                case CardTarget.Back: return new List<Unit> { alive[alive.Count - 1] }; // 후방: 살아 있는 가장 뒤
                case CardTarget.Chosen: return ctx.Chosen != null && ctx.Chosen.Alive ? new List<Unit> { ctx.Chosen } : new List<Unit>();
                case CardTarget.AllEnemies: return alive;
                case CardTarget.Random:
                    if (ctx.RandomPick == null) ctx.RandomPick = Rng.Pick(alive);
                    return ctx.RandomPick.Alive ? new List<Unit> { ctx.RandomPick } : new List<Unit>();
                case CardTarget.StrongestEnemy: return new List<Unit> { Strongest(alive) };
                default: return new List<Unit>();
            }
        }

        List<Unit> AllyTargets(CardContext ctx)
        {
            var a = ctx.Actor;
            switch (ctx.Def.Target)
            {
                case CardTarget.ChosenAlly:
                case CardTarget.DownedAlly: return ctx.Chosen != null ? new List<Unit> { ctx.Chosen } : new List<Unit>();
                case CardTarget.AllAllies: return Allies.Where(x => x.Alive).Cast<Unit>().ToList();
                case CardTarget.AllAlliesExceptSelf: return Allies.Where(x => x.Alive && x != a).Cast<Unit>().ToList();
                case CardTarget.StrongestAlly:
                {
                    var alive = Allies.Where(x => x.Alive).Cast<Unit>().ToList();
                    return alive.Count == 0 ? alive : new List<Unit> { Strongest(alive) };
                }
                default: return new List<Unit> { a }; // 자신 (또는 적 대상 카드의 아군 효과)
            }
        }

        // ---------- 특수 ----------

        /// <summary>
        /// 보호막 나누기: 내 보호막을 다른 살아 있는 아군에게 방어도로 똑같이 나눔. 내 보호막은 사라짐.
        /// 나머지는 ① 현재 체력 낮은 → ② 최대 체력 낮은 → ③ 무작위 아군 1명에게.
        /// </summary>
        void ShareShield(AllyUnit a)
        {
            var others = Allies.Where(x => x.Alive && x != a).ToList();
            int total = a.Shield;
            a.Shield = 0;
            if (others.Count == 0 || total <= 0) return;

            int each = total / others.Count, rest = total % others.Count;
            foreach (var o in others) o.Block += each;
            if (rest > 0)
            {
                int minHp = others.Min(o => o.Hp);
                var low = others.Where(o => o.Hp == minHp).ToList();
                int minMax = low.Min(o => o.MaxHp);
                low = low.Where(o => o.MaxHp == minMax).ToList();
                Rng.Pick(low).Block += rest;
            }
        }

        void Revive(Unit t, int percent)
        {
            if (!t.Downed) return;
            t.Downed = false;
            t.Hp = Math.Max(1, Percent(t.MaxHp, percent));
            t.Block = 0; t.Shield = 0;
            Log.Add(L.F("  {0} 부활 (체력 {1})", t.Name, t.Hp));
            EmitRevive(t);
        }

        /// <summary>오늘의 운세: 무작위로 하나 — 공격력/마법력 +N · 카드 2장 뽑기 · 방어도 M.</summary>
        void Fortune(CardContext ctx, int power, int block)
        {
            foreach (var t in AllyTargets(ctx))
            {
                var ally = (AllyUnit)t;
                switch (Rng.Next(3))
                {
                    case 0: ally.AddPower(ally.Kind, power); Log.Add(L.F("  운세: {0} 힘 +{1}", ally.Name, power)); break;
                    case 1: Draw(ally, 2); Log.Add(L.F("  운세: {0} 카드 2장", ally.Name)); break;
                    default: ally.Block += block; Log.Add(L.F("  운세: {0} 방어도 +{1}", ally.Name, block)); break;
                }
            }
        }
    }
}
