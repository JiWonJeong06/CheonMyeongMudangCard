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
            op.StartsWith("x2_if_") || op == "ramp_per_hit" || op == "gain_block_from_hp" || op == "heal_from_hp" || op == "heal_from_hit"
            || op == "lifesteal_hit" || op == "pierce_hit" || op == "fx_on_hit";

        void ResolveCard(AllyUnit actor, CardInstance card, Unit chosen)
        {
            var ctx = new CardContext
            {
                Actor = actor, Def = card.Def, Chosen = chosen,
                AttackedBeforeThisCard = new HashSet<int>(actor.EnemiesAttackedThisTurn),
            };
            RunSteps(ctx, card.Def.Effects, 0, card.Def.Effects.Count);
        }

        /// <summary>조각 [from, to)를 차례로: 「if」는 다음 조각을 건너뛸지, 「pick」은 다음 M조각 중 K개만.</summary>
        void RunSteps(CardContext ctx, List<EffectStep> steps, int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                var s = steps[i];
                if (IsModifier(s.Op)) continue;
                if (s.Op == "if")
                {
                    int next = NextGroup(steps, i + 1, to);
                    if (!Condition(ctx, s.Args[0])) i = next - 1;
                    continue;
                }
                if (s.Op == "pick")
                {
                    int k = Val(ctx, s, 0), m = Val(ctx, s, 1);
                    var groups = new List<(int start, int end)>();
                    int at = i + 1;
                    for (int g = 0; g < m && at < to; g++) { int e = NextGroup(steps, at, to); groups.Add((at, e)); at = e; }
                    foreach (var (gs, ge) in Pick(ctx, groups, k).OrderBy(x => x.start)) RunSteps(ctx, steps, gs, ge);
                    i = at - 1;
                    continue;
                }
                var mods = new List<EffectStep>();
                for (int j = i + 1; j < to && IsModifier(steps[j].Op); j++) mods.Add(steps[j]);
                var watch = WatchStats();
                RunStep(ctx, s, mods);
                EmitStatChanges(watch);
                if (State != BattleState.Running) return;
            }
        }

        /// <summary>조각 하나 + 붙은 조건 조각이 끝나는 위치.</summary>
        static int NextGroup(List<EffectStep> steps, int at, int to)
        {
            int j = at + 1;
            while (j < to && IsModifier(steps[j].Op)) j++;
            return Math.Min(j, to);
        }

        bool Condition(CardContext ctx, string cond)
        {
            var a = ctx.Actor;
            switch (cond)
            {
                case "kill": return ctx.KilledAny;
                case "self_hp_half": return a.Hp * 2 <= a.MaxHp;
                case "third_attack": return a.AttacksPlayedThisTurn == 3;
                case "combo": return a.ComboThisTurn;
                default: return false;
            }
        }

        /// <summary>무작위 K개 (서로 다른 것). 길운이면 한 번 더 굴려 앞쪽(먼저 적은 쪽)을 고르고 길운 1이 준다.</summary>
        List<(int start, int end)> Pick(CardContext ctx, List<(int start, int end)> groups, int k)
        {
            var left = groups.ToList();
            var chosen = new List<(int, int)>();
            var lucky = UseLuck(ctx.Chosen != null && ctx.Chosen.IsAlly && ctx.Chosen.Has(Fx.Luck) ? ctx.Chosen : ctx.Actor);
            for (int n = 0; n < k && left.Count > 0; n++)
            {
                int r = Rng.Next(left.Count);
                if (lucky) r = Math.Min(r, Rng.Next(left.Count));
                chosen.Add(left[r]);
                left.RemoveAt(r);
            }
            return chosen;
        }

        /// <summary>길운이 있으면 1 줄이고 true.</summary>
        bool UseLuck(Unit u)
        {
            if (u == null || !u.Has(Fx.Luck)) return false;
            u.FxVal[(int)Fx.Luck]--;
            Log.Add(L.F("  {0}: 길운 — 한 번 더 굴림", u.Name));
            return true;
        }

        int Val(CardContext ctx, EffectStep s, int index) => s.Int(index, ctx.Def.N, ctx.Def.M);

        /// <summary>조각의 대상: @대상이 있으면 그것, 없으면 카드 대상 (적 쪽 효과면 적, 아니면 아군).</summary>
        List<Unit> Scoped(CardContext ctx, EffectStep s, bool enemyDefault)
        {
            var a = ctx.Actor;
            switch (s.Scope)
            {
                case null: return enemyDefault ? EnemyTargets(ctx) : AllyTargets(ctx);
                case "self": return new List<Unit> { a };
                case "ally": return AllyTargets(ctx);
                case "allies": return Allies.Where(x => x.Alive).Cast<Unit>().ToList();
                case "others": return Allies.Where(x => x.Alive && x != a).Cast<Unit>().ToList();
                case "random_ally":
                {
                    var alive = Allies.Where(x => x.Alive).Cast<Unit>().ToList();
                    return alive.Count == 0 ? alive : new List<Unit> { Rng.Pick(alive) };
                }
                case "downed": return Allies.Where(x => x.Downed && !x.IsSummon).Cast<Unit>().ToList();
                case "target": return EnemyTargets(ctx);
                case "enemies": return LivingEnemies();
                case "front": { var e = LivingEnemies(); return e.Count == 0 ? e : new List<Unit> { e[0] }; }
                case "back": { var e = LivingEnemies(); return e.Count == 0 ? e : new List<Unit> { e[e.Count - 1] }; }
                default: return new List<Unit>();
            }
        }

        void RunStep(CardContext ctx, EffectStep s, List<EffectStep> mods)
        {
            var a = ctx.Actor;
            List<Unit> Allyish() => Scoped(ctx, s, false);
            switch (s.Op)
            {
                case "none": break;
                case "need_combo": break; // 쓸 수 있는지는 PlayCard에서 확인

                // ---- 피해 ----
                case "dmg":
                    DamageStep(ctx, s, Scale(Val(ctx, s, 0)), s.Args.Count > 1 ? Val(ctx, s, 1) : 1, mods);
                    break;
                case "dmg_chance":
                {
                    int hits = RollHits(s.Args[1]);
                    if (UseLuck(a)) hits = Math.Max(hits, RollHits(s.Args[1]));
                    DamageStep(ctx, s, Scale(Val(ctx, s, 0)), hits, mods);
                    break;
                }
                case "dmg_equal_block":
                    DamageStep(ctx, s, a.Block, 1, mods);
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
                    foreach (var t in Allyish()) t.Block += Doubled(ctx, Scale(Val(ctx, s, 0)), mods, t);
                    break;
                case "block_self":
                    a.Block += Doubled(ctx, Scale(Val(ctx, s, 0)), mods, a);
                    break;
                case "block_self_per_enemy":
                    a.Block += Val(ctx, s, 0) * LivingEnemies().Count;
                    break;
                case "shield":
                    foreach (var t in Allyish()) GainShield(t, Scale(Val(ctx, s, 0)));
                    break;
                case "shield_self":
                    GainShield(a, Scale(Val(ctx, s, 0)));
                    break;
                case "share_shield":
                    ShareShield(a);
                    break;
                case "on_kill_block_self":
                    if (ctx.KilledAny) a.Block += Val(ctx, s, 0);
                    break;
                case "on_kill_energy_self":
                    if (ctx.KilledAny) a.Energy = Math.Min(a.Def.EnergyMax, a.Energy + Val(ctx, s, 0));
                    break;

                // ---- 회복 · 부활 ----
                case "heal":
                    foreach (var t in Allyish()) Heal(t, Scale(Val(ctx, s, 0)));
                    break;
                case "heal_self_per_kill":
                    Heal(a, a.KillsThisBattle);
                    break;
                case "regen":
                    foreach (var t in Allyish()) ApplyFx(t, Fx.Regen, Val(ctx, s, 0), 0, a);
                    break;
                case "revive":
                    foreach (var t in Allyish()) Revive(t, Val(ctx, s, 0));
                    break;

                // ---- 카드 · 에너지 ----
                case "draw":
                    foreach (var t in Allyish()) Draw((AllyUnit)t, Val(ctx, s, 0));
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
                    foreach (var t in Allyish()) ((AllyUnit)t).PendingEnergy += Val(ctx, s, 0);
                    break;
                case "next_attack_cost_down_self":
                    a.NextAttackCostDown += Val(ctx, s, 0);
                    break;
                case "next_attack_dmg_up_self":
                    a.NextAttackDamageUp += Val(ctx, s, 0);
                    break;

                // ---- 공격력 · 마법력 (이번 차례) ----
                case "power":
                    foreach (var t in Allyish()) GivePower(a, t, Val(ctx, s, 0));
                    break;
                case "power_self":
                    GivePower(a, a, Val(ctx, s, 0));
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
                        Scoped(ctx, s, TargetsEnemies(ctx.Def.Target));
                    foreach (var t in list) ApplyFx(t, f, v, r, a);
                    break;
                }
                case "fx_scatter":
                {
                    FxInfo.TryParse(s.Args[0], out var f);
                    int v = Val(ctx, s, 1), times = Val(ctx, s, 2);
                    for (int n = 0; n < times; n++)
                    {
                        var alive = LivingEnemies();
                        if (alive.Count == 0) break;
                        ApplyFx(Rng.Pick(alive), f, v, 0, a);
                    }
                    break;
                }
                case "immune":
                    foreach (var t in Allyish()) ApplyImmune(t, s.Args[0], Val(ctx, s, 1), s.Args.Count > 2 ? Val(ctx, s, 2) : 0);
                    break;
                case "resist_up":
                {
                    int v = Val(ctx, s, 0), r = s.Args.Count > 1 ? Val(ctx, s, 1) : 0;
                    foreach (var t in Allyish()) { ApplyFx(t, Fx.PhysResistUp, v, r, a); ApplyFx(t, Fx.MagicResistUp, v, r, a); }
                    break;
                }
                case "cleanse":
                    foreach (var t in Allyish()) Cleanse(t, s.Args.Count > 0 ? Val(ctx, s, 0) : 0);
                    break;
                case "cleanse_fx":
                {
                    FxInfo.TryParse(s.Args[0], out var f);
                    foreach (var t in Allyish()) Cleanse(t, 0, f);
                    break;
                }
                case "dispel":
                    foreach (var t in Scoped(ctx, s, true)) Dispel(t, s.Args.Count > 0 ? Val(ctx, s, 0) : 0);
                    break;
                case "dispel_fx":
                    foreach (var t in Scoped(ctx, s, true)) Dispel(t, 0, s.Args[0]);
                    break;
                case "strip_fortify_enemies":
                    foreach (var t in LivingEnemies()) ClearFx(t, Fx.Fortify);
                    break;
                case "break":
                    foreach (var t in Scoped(ctx, s, true)) BreakPlan(t, Val(ctx, s, 0));
                    break;

                // ---- 기타 ----
                case "fortune":
                    Fortune(ctx, Val(ctx, s, 0), Val(ctx, s, 1));
                    break;

                default:
                    throw new InvalidOperationException($"효과 「{s.Op}」의 동작이 아직 없음");
            }
        }

        /// <summary>공격력 · 마법력 주기 (이번 차례). 한주원 「부적술」: 한주원이 주면 더 주고 회복.</summary>
        void GivePower(AllyUnit giver, Unit t, int amount)
        {
            if (!(t is AllyUnit ally) || ally.Downed) return;
            if (Is(giver, "han_juwon"))
            {
                amount += giver.Passive.P("plus");
                if (giver.Passive.P("heal") > 0) Heal(ally, giver.Passive.P("heal"));
            }
            ally.AddTempPower(ally.Kind, amount);
        }

        // ---------- 피해 ----------

        void DamageStep(CardContext ctx, EffectStep s, int baseDamage, int hits, List<EffectStep> mods)
        {
            var a = ctx.Actor;
            ctx.KilledAny = false;
            int ramp = mods.Where(m => m.Op == "ramp_per_hit").Sum(m => Val(ctx, m, 0));
            bool pierce = mods.Any(m => m.Op == "pierce_hit");
            int flatBonus = a.PowerFor(a.Kind) + a.NextAttackDamageUp
                            + (ctx.Def.Target == CardTarget.Chosen || ctx.Def.Target == CardTarget.Back ? a.ChosenBackBonus : 0);

            void Hit(Unit t, int hitIndex)
            {
                int raw = Doubled(ctx, baseDamage + ramp * hitIndex + flatBonus, mods, t);
                var r = DealDamage(a, t, raw, a.Range, a.Kind, true, pierce);
                a.EnemiesAttackedThisTurn.Add(t.UnitId);
                if (r.Killed) ctx.KilledAny = true;
                foreach (var m in mods)
                {
                    if (m.Op == "gain_block_from_hp" && r.HpLost > 0) a.Block += r.HpLost;           // 막힌 양은 방어도로 안 바뀜
                    if ((m.Op == "heal_from_hp" || m.Op == "lifesteal_hit") && r.HpLost > 0) Heal(a, r.HpLost);
                    if (m.Op == "heal_from_hit" && r.HpLost + r.Blocked > 0) Heal(a, r.HpLost + r.Blocked);
                    if (m.Op == "fx_on_hit" && t.Alive && FxInfo.TryParse(m.Args[0], out var f))
                        ApplyFx(t, f, Val(ctx, m, 1), m.Args.Count > 2 ? Val(ctx, m, 2) : 0, a);
                }
            }

            // 무작위 여러 번도 고른 적 1명에게만, 쓰러지면 남은 타격은 버림 (2026-12-16 정지원)
            foreach (var t in Scoped(ctx, s, true))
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
                    "x2_if_debuffed" => HasDebuff(target),
                    _ => false,
                };
                if (on) value *= 2;
            }
            return value;
        }

        static bool HasDebuff(Unit u)
        {
            for (int i = 0; i < FxInfo.Count; i++) if (u.FxVal[i] > 0 && FxInfo.IsNegative((Fx)i)) return true;
            return false;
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
                case CardTarget.Chosen: return ctx.Chosen != null && ctx.Chosen.Alive && !ctx.Chosen.IsAlly ? new List<Unit> { ctx.Chosen } : new List<Unit>();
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

        /// <summary>파훼: 적이 이번에 낼 카드를 앞에서부터 N장 없앤다 (버린 더미로).</summary>
        void BreakPlan(Unit u, int n)
        {
            if (!(u is EnemyUnit e) || e.Downed) return;
            for (int i = 0; i < n && e.Planned.Count > 0; i++)
            {
                var card = e.Planned[0];
                e.Planned.RemoveAt(0);
                if (e.Hand.Remove(card)) e.DiscardPile.Add(card);
                Log.Add(L.F("  {0}: 파훼 — 「{1}」을(를) 못 냄", e.Name, card.Name));
            }
            EmitBuff(e, "break", n);
        }

        /// <summary>오늘의 운세: 무작위로 하나 — 공격력/마법력 +N · 카드 2장 뽑기 · 방어도 M.</summary>
        void Fortune(CardContext ctx, int power, int block)
        {
            foreach (var t in AllyTargets(ctx))
            {
                var ally = (AllyUnit)t;
                switch (Rng.Next(3))
                {
                    case 0: GivePower(ctx.Actor, ally, power); Log.Add(L.F("  운세: {0} 힘 +{1}", ally.Name, power)); break;
                    case 1: Draw(ally, 2); Log.Add(L.F("  운세: {0} 카드 2장", ally.Name)); break;
                    default: ally.Block += block; Log.Add(L.F("  운세: {0} 방어도 +{1}", ally.Name, block)); break;
                }
            }
        }
    }
}
