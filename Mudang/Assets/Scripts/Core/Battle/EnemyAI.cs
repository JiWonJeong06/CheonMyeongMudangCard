using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 적 행동: enemy_actions.csv의 순서대로 하되, 가끔 무작위로 다른 행동을 고른다.
    /// 보스 2단계 · 손톱 먹은 쥐 둔갑 · 야광귀 도망 · 원귀 부르기도 여기서 처리한다.
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>「임시」 정해진 순서 대신 무작위 행동을 고를 확률 (%).</summary>
        public const int RandomActionPercent = 25;

        /// <summary>「임시」 한 전투에 나올 수 있는 적 최대 수 (기획: 1~4마리).</summary>
        public const int MaxEnemies = 4;

        // ================= 행동 고르기 =================

        EnemyIntent ChooseEnemyAction(EnemyUnit e)
        {
            var list = UsableActions(e);
            if (list.Count == 0) return TempEnemyBrain.Choose(e);

            int index = e.ActionIndex % list.Count;
            e.ActionIndex++;
            if (list.Count > 1 && Rng.Next(100) < RandomActionPercent)
            {
                int other = Rng.Next(list.Count - 1);
                index = other >= index ? other + 1 : other;
            }
            return new EnemyIntent(list[index]);
        }

        List<EnemyActionDef> UsableActions(EnemyUnit e)
        {
            IEnumerable<EnemyActionDef> source;
            if (e.MimicActions != null) source = e.MimicActions;
            else if (db.EnemyActions.TryGetValue(e.Def.Id, out var all))
                source = all.Where(a => a.Phase == 0 || a.Phase == e.Phase);
            else return new List<EnemyActionDef>();

            // 2단계 전용 행동이 있으면 2단계에서는 그것부터
            if (e.Phase == 2) source = source.OrderBy(a => a.Phase == 2 ? 0 : 1).ThenBy(a => a.Order);
            return source.Where(a => CanUse(e, a)).ToList();
        }

        bool CanUse(EnemyUnit e, EnemyActionDef a)
        {
            foreach (var step in a.Effects)
            {
                switch (step.Op)
                {
                    case "summon": if (Enemies.Count(x => x.Alive) >= MaxEnemies || SummonPool().Count == 0) return false; break;
                    case "revive_ally": if (!Enemies.Any(x => x != e && x.Downed && !x.Fled)) return false; break;
                    case "flee": if (e.StolenJade <= 0) return false; break;
                }
            }
            return true;
        }

        void SetNextIntent(EnemyUnit e)
        {
            e.Intent = EnemyBrain(e);
            e.Intent.Target = PickAllyTarget(e.Intent.TargetType);
        }

        Unit PickAllyTarget(EnemyTarget t)
        {
            var alive = Allies.Where(a => a.Alive).OrderBy(a => a.Slot).ToList();
            if (alive.Count == 0) return null;
            switch (t)
            {
                case EnemyTarget.Front: return alive[0];
                case EnemyTarget.Back: return alive[alive.Count - 1];
                case EnemyTarget.Random: return Rng.Pick(alive);
                case EnemyTarget.LowestHp:
                    // 체력이 가장 낮은 아군 (같으면 앞쪽)
                    return alive.OrderBy(a => a.Hp).ThenBy(a => a.Slot).First();
                default: return null;
            }
        }

        // ================= 차례 =================

        /// <summary>적 차례 시작: 보스 2단계로 바뀌기 · 쥐 재둔갑.</summary>
        void BeforeEnemyActs(EnemyUnit e)
        {
            bool half = e.Hp * 2 < e.MaxHp;

            if (half && e.Phase == 1 && db.EnemyActions.TryGetValue(e.Def.Id, out var acts) && acts.Any(a => a.Phase == 2))
            {
                e.Phase = 2;
                e.ActionsPerRound = 2;
                e.ActionIndex = 0;
                int eaten = 0;
                foreach (var minion in Enemies.Where(x => x.SummonedBy == e && x.Alive))
                {
                    eaten += minion.Hp;
                    minion.Hp = 0;
                    minion.Downed = true;
                }
                Log.Add($"{e.Name}: 2단계! 부른 원귀를 먹고 커짐 (한 바퀴에 2번 행동)");
                if (eaten > 0) Heal(e, eaten);
                SetNextIntent(e);
            }

            if (half && e.Disguise != null && !e.Redisguised)
            {
                e.Redisguised = true;
                Disguise(e);
                SetNextIntent(e);
            }
        }

        void EnemyAct(EnemyUnit e)
        {
            var intent = e.Intent;
            if (intent == null) { SetNextIntent(e); return; }
            var a = intent.Action;

            // 노리던 대상이 쓰러졌으면 같은 방식으로 다시 고름
            if (intent.Target == null || intent.Target.Downed) intent.Target = PickAllyTarget(a.Target);

            bool attack = HasDamage(a.Effects);
            if (attack && e.Has(Fx.AttackSeal))
            {
                Log.Add($"{e.Name}: 공격 봉인 — 「{a.Name}」을 못 함");
                EmitBuff(e, "sealed", 0);
                SetNextIntent(e);
                return;
            }
            Log.Add($"{e.Name}: 「{a.Name}」" + (intent.Target != null ? $" → {intent.Target.Name}" : ""));
            EmitAct(e, a.Name, attack, a.Range, intent.Target);
            foreach (var step in a.Effects)
            {
                if (e.Downed) break; // 반격 등으로 쓰러짐
                if (e.Has(Fx.HealSeal) && step.Op.StartsWith("heal")) { Log.Add($"  {e.Name}: 회복 봉인"); continue; }
                var watch = WatchStats();
                RunEnemyStep(e, intent, step);
                EmitStatChanges(watch);
            }
            GaugeAfterEnemyAction();
            if (attack && e.Alive) DotTick(e, Fx.Bleed); // 출혈: 공격한 뒤
            if (e.Alive) SetNextIntent(e);
        }

        List<Unit> PartyTargets(EnemyIntent intent)
        {
            if (intent.TargetType == EnemyTarget.AllParty) return Allies.Where(x => x.Alive).Cast<Unit>().ToList();
            return intent.Target != null && intent.Target.Alive ? new List<Unit> { intent.Target } : new List<Unit>();
        }

        void RunEnemyStep(EnemyUnit e, EnemyIntent intent, EffectStep step)
        {
            var a = intent.Action;
            int V(int i) => step.Int(i, a.N, a.M);
            var foes = Enemies.Where(x => x.Alive).ToList(); // 적 쪽 동료 (자신 포함)

            switch (step.Op)
            {
                case "dmg":
                {
                    int dmg = V(0);
                    int hits = step.Args.Count > 1 ? V(1) : 1;
                    if (intent.TargetType == EnemyTarget.Random && hits > 1)
                    {
                        // 무작위 여러 번: 때릴 때마다 새로 고름
                        for (int h = 0; h < hits && e.Alive; h++)
                        {
                            var t = PickAllyTarget(EnemyTarget.Random);
                            if (t == null) break;
                            DealDamage(e, t, dmg + e.PowerFor(a.Kind), a.Range, a.Kind);
                        }
                        break;
                    }
                    foreach (var t in PartyTargets(intent))
                        for (int h = 0; h < hits && t.Alive && e.Alive; h++)
                            DealDamage(e, t, dmg + e.PowerFor(a.Kind), a.Range, a.Kind);
                    break;
                }
                case "strip_block":
                    foreach (var t in PartyTargets(intent))
                    {
                        t.Block = 0; t.Shield = 0;
                        Log.Add($"  {t.Name}: 방어도 · 보호막이 모두 없어짐");
                    }
                    break;
                case "drain_energy":
                    foreach (var t in PartyTargets(intent).OfType<AllyUnit>())
                    {
                        t.PendingEnergy -= V(0);
                        Log.Add($"  {t.Name}: 다음 차례 에너지 -{V(0)}");
                    }
                    break;
                case "steal_gold":
                    e.StolenJade += V(0);
                    Log.Add($"  {e.Name}: 옥구슬 {V(0)}을 훔침 (모두 {e.StolenJade})");
                    break;
                case "flee":
                    e.Fled = true;
                    e.Downed = true;
                    JadeStolen += e.StolenJade;
                    Log.Add($"  {e.Name}: 옥구슬 {e.StolenJade}을 들고 도망침");
                    break;
                case "block_self": e.Block += V(0); Log.Add($"  {e.Name}: 방어도 +{V(0)}"); break;
                case "shield_self": e.Shield += V(0); Log.Add($"  {e.Name}: 보호막 +{V(0)}"); break;
                case "power_self": e.AddPower(a.Kind, V(0)); Log.Add($"  {e.Name}: {PowerName(a.Kind)} +{V(0)}"); break;
                case "heal_self": Heal(e, V(0)); break;
                case "undying_self": e.Undying = true; break;
                case "block_allies": foreach (var f in foes) f.Block += V(0); Log.Add($"  적 전체: 방어도 +{V(0)}"); break;
                case "shield_allies": foreach (var f in foes) f.Shield += V(0); Log.Add($"  적 전체: 보호막 +{V(0)}"); break;
                case "power_allies": foreach (var f in foes) f.AddPower(a.Kind, V(0)); Log.Add($"  적 전체: {PowerName(a.Kind)} +{V(0)}"); break;
                case "heal_allies": foreach (var f in foes) Heal(f, V(0)); break;
                case "heal_lowest_ally":
                    Heal(foes.OrderBy(f => (double)f.Hp / f.MaxHp).First(), V(0));
                    break;
                case "revive_ally":
                {
                    var downed = Enemies.Where(x => x != e && x.Downed && !x.Fled).ToList();
                    if (downed.Count == 0) break;
                    var r = Rng.Pick(downed);
                    r.Downed = false;
                    r.Hp = Math.Max(1, Percent(r.MaxHp, V(0)));
                    r.Block = 0; r.Shield = 0;
                    Log.Add($"  {r.Name}: 체력 {r.Hp}로 부활");
                    EmitRevive(r);
                    SetNextIntent(r);
                    break;
                }
                case "summon": Summon(e, V(0), V(1)); break;
                case "mimic": break; // 둔갑한 뒤에는 고유 카드를 쓰므로 여기 오지 않음
                case "fx":
                case "fx_self":
                case "fx_foes":
                {
                    FxInfo.TryParse(step.Args[0], out var f);
                    int r = step.Args.Count > 2 ? V(2) : 0;
                    var list = step.Op == "fx_self" ? new List<Unit> { e } : step.Op == "fx_foes" ? foes.Cast<Unit>().ToList() : PartyTargets(intent);
                    foreach (var t in list) ApplyFx(t, f, V(1), r, e);
                    break;
                }
            }
        }

        static string PowerName(AttackKind k) => k == AttackKind.Physical ? "공격력" : "마법력";

        // ================= 원귀 부르기 =================

        List<EnemyDef> SummonPool() =>
            db.Enemies.Values.Where(d => d.Tier == EnemyTier.Normal && d.Group != null && d.Group.StartsWith("원귀")
                                         && db.EnemyActions.ContainsKey(d.Id)).ToList();

        void Summon(EnemyUnit boss, int min, int max)
        {
            var pool = SummonPool();
            int count = min + Rng.Next(Math.Max(1, max - min + 1));
            for (int i = 0; i < count; i++)
            {
                if (Enemies.Count(x => x.Alive) >= MaxEnemies || pool.Count == 0) break;
                // 자리가 모자라면 쓰러진 졸개를 치움
                if (Enemies.Count >= MaxEnemies)
                {
                    var gone = Enemies.FirstOrDefault(x => x.Downed && !x.IsBoss);
                    if (gone == null) break;
                    Enemies.Remove(gone);
                }
                var def = Rng.Pick(pool);
                var minion = new EnemyUnit(nextUnitId++, def, nextEnemyOrder++) { SummonedBy = boss };
                Enemies.Add(minion);
                SetNextIntent(minion);
                Log.Add($"  {minion.Name}이(가) 나타남");
            }
        }

        // ================= 손톱 먹은 쥐: 둔갑 =================

        bool IsMimic(EnemyUnit e) =>
            db.EnemyActions.TryGetValue(e.Def.Id, out var acts) && acts.Any(a => a.Effects.Any(s => s.Op == "mimic"));

        /// <summary>파티 중 무작위 1명(지금 둔갑한 캐릭터 말고)으로 둔갑해 그 캐릭터의 고유 카드를 따라 쓴다.</summary>
        void Disguise(EnemyUnit e)
        {
            var choices = Allies.Where(x => x.Alive && x.Def != e.Disguise).ToList();
            if (choices.Count == 0) choices = Allies.Where(x => x.Alive).ToList();
            if (choices.Count == 0) return;
            var ch = Rng.Pick(choices).Def;
            e.Disguise = ch;
            e.ActionIndex = 0;
            e.MimicActions = db.Cards.Values.Where(c => c.OwnerCharacterId == ch.Id)
                .OrderBy(c => c.Id).Select(c => MimicAction(c, ch)).Where(x => x != null).ToList();
            Log.Add($"{e.Name}: {ch.Name}(으)로 둔갑!");
        }

        /// <summary>아군 카드 → 적 행동. 적에게 뜻이 없는 효과(뽑기 · 에너지 등)는 빼고, 남는 게 없으면 null.</summary>
        static EnemyActionDef MimicAction(CardDef c, CharacterDef ch)
        {
            bool toAllFoes = c.Target == CardTarget.AllAllies || c.Target == CardTarget.AllAlliesExceptSelf;
            var steps = new List<EffectStep>();
            void Add(string op, params int[] v) => steps.Add(new EffectStep(op, v.Select(x => x.ToString()).ToList()));

            foreach (var s in c.Effects)
            {
                int V(int i) => s.Int(i, c.N, c.M);
                switch (s.Op)
                {
                    case "dmg": if (s.Args.Count > 1) Add("dmg", V(0), V(1)); else Add("dmg", V(0)); break;
                    case "dmg_chance": Add("dmg", V(0), 3); break; // 확률표 대신 가장 흔한 3번
                    case "block_self": Add("block_self", V(0)); break;
                    case "shield_self": Add("shield_self", V(0)); break;
                    case "block": Add(toAllFoes ? "block_allies" : "block_self", V(0)); break;
                    case "shield": Add(toAllFoes ? "shield_allies" : "shield_self", V(0)); break;
                    case "heal": Add(toAllFoes ? "heal_allies" : "heal_lowest_ally", V(0)); break;
                    case "revive": Add("revive_ally", V(0)); break;
                    case "power_self":
                    case "power": Add("power_self", V(0)); break;
                    case "undying_self": Add("undying_self"); break;
                    case "fortune": Add("power_self", V(0)); Add("block_self", V(1)); break;
                }
            }
            if (steps.Count == 0) return null;

            EnemyTarget target;
            switch (c.Target)
            {
                case CardTarget.Front: target = EnemyTarget.Front; break;
                case CardTarget.Back: target = EnemyTarget.Back; break;
                case CardTarget.Chosen:
                case CardTarget.Random: target = EnemyTarget.Random; break; // 지정 → 무작위 아군 1명
                case CardTarget.AllEnemies: target = EnemyTarget.AllParty; break;
                default: target = toAllFoes ? EnemyTarget.AllFoes : EnemyTarget.Self; break;
            }
            return new EnemyActionDef
            {
                EnemyId = "mimic", Name = c.Name, Target = target, Effects = steps,
                Range = ch.Range, Kind = ch.Kind,
                EffectScriptText = string.Join(" ; ", steps),
            };
        }
    }
}
