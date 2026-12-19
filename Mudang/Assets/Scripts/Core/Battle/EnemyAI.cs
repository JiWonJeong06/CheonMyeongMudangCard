using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 적 행동 (2026-12-16 정지원): enemy_actions.csv의 행동이 적의 카드. 캐릭터처럼 덱 · 손패 · 에너지로 차례마다 여러 장을 낸다.
    /// 보스 2단계 · 손톱 먹은 쥐 둔갑 · 야광귀 도망 · 원귀 부르기도 여기서 처리한다.
    /// </summary>
    public sealed partial class Battle
    {
        /// <summary>「임시」 적 차례마다 받는 에너지 · 모을 수 있는 최대 에너지 · 손패 장수 (캐릭터와 같은 규칙, 2026-12-16 정지원).</summary>
        public const int EnemyEnergyPerTurn = 3, EnemyEnergyMax = 10, EnemyHandSize = 5;

        /// <summary>「임시」 한 전투에 나올 수 있는 적 최대 수 (기획: 1~4마리).</summary>
        public const int MaxEnemies = 4;

        // ================= 적 덱 · 손패 =================

        /// <summary>덱을 새로 만듦: 행동마다 「장수」만큼 (둔갑한 쥐는 따라 쓰는 고유 카드 2장씩). 지금 단계의 카드만.</summary>
        void BuildEnemyDeck(EnemyUnit e)
        {
            e.DrawPile.Clear(); e.Hand.Clear(); e.DiscardPile.Clear(); e.Planned.Clear();
            if (e.MimicActions != null)
                foreach (var a in e.MimicActions) for (int i = 0; i < a.Copies; i++) e.DrawPile.Add(a);
            else if (db.EnemyActions.TryGetValue(e.Def.Id, out var all))
                foreach (var a in all.Where(a => a.Phase == 0 || a.Phase == e.Phase))
                    for (int i = 0; i < a.Copies; i++) e.DrawPile.Add(a);
            Rng.Shuffle(e.DrawPile);
        }

        void EnemyDraw(EnemyUnit e, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (e.DrawPile.Count == 0)
                {
                    if (e.DiscardPile.Count == 0) return;
                    e.DrawPile.AddRange(e.DiscardPile);
                    e.DiscardPile.Clear();
                    Rng.Shuffle(e.DrawPile);
                }
                e.Hand.Add(e.DrawPile[e.DrawPile.Count - 1]);
                e.DrawPile.RemoveAt(e.DrawPile.Count - 1);
            }
        }

        /// <summary>다음 차례 시작에 가질 에너지: 남은 것 + 3 (보스 2단계는 +6) + 장비 등, 최대 10.</summary>
        int NextEnemyEnergy(EnemyUnit e) =>
            Math.Max(0, Math.Min(EnemyEnergyMax, e.Energy + EnemyEnergyPerTurn * e.ActionsPerRound + e.PendingEnergy));

        /// <summary>
        /// 다음 차례 준비: 남은 손패를 버리고 새로 5장 뽑은 뒤, 다음 차례 에너지 안에서 낼 카드를 무작위 순서로 고른다.
        /// 머리 위에는 고른 장수만 보인다 (내용 · 대상은 숨김).
        /// </summary>
        void PlanEnemyCards(EnemyUnit e)
        {
            if (e.DrawPile.Count + e.Hand.Count + e.DiscardPile.Count == 0) BuildEnemyDeck(e);
            e.DiscardPile.AddRange(e.Hand);
            e.Hand.Clear();
            e.Planned.Clear();
            EnemyDraw(e, EnemyHandSize + e.ExtraDraw);
            e.ExtraDraw = 0;
            int energy = NextEnemyEnergy(e);
            var order = e.Hand.ToList();
            Rng.Shuffle(order);
            foreach (var a in order)
                if (a.Cost <= energy && CanUse(e, a)) { e.Planned.Add(a); energy -= a.Cost; }
        }

        bool CanUse(EnemyUnit e, EnemyActionDef a)
        {
            foreach (var step in a.Effects)
            {
                switch (step.Op)
                {
                    case "summon": if (Enemies.Count(x => x.Alive) >= MaxEnemies || SummonPool().Count == 0) return false; break;
                    case "revive_ally": if (!Enemies.Any(x => x != e && x.Downed && !x.Fled)) return false; break;
                    case "flee": if (e.StolenCoins <= 0) return false; break;
                    case "mimic": return false;
                }
            }
            return true;
        }

        /// <summary>시험용 EnemyBrain이 있거나 행동 표에 없는 시험용 적이면 옛 방식 (행동 1개, 대상은 행동에 적힌 대로).</summary>
        bool UsesIntent(EnemyUnit e) => EnemyBrain != null || (e.MimicActions == null && !db.EnemyActions.ContainsKey(e.Def.Id));

        /// <summary>다음 차례 정하기. 옛 방식이면 행동 1개, 아니면 카드 고르기.</summary>
        void SetNextIntent(EnemyUnit e)
        {
            if (UsesIntent(e))
            {
                e.Intent = EnemyBrain != null ? EnemyBrain(e) : TempEnemyBrain.Choose(e);
                if (e.Intent != null) e.Intent.Target = PickAllyTarget(e, e.Intent.TargetType);
                return;
            }
            PlanEnemyCards(e);
        }

        /// <summary>
        /// 노릴 아군 1명 (2026-12-16 정지원): 누굴 노릴지는 미리 보이지 않는다. 기본은 무작위,
        /// 적 특징(enemies.csv 노림)에 따라 그 확률만큼 앞 · 뒤 · 체력 낮은 아군을 먼저 고른다. 전체 · 자신 · 동료 대상이면 null.
        /// 시험용 EnemyBrain이면 행동에 적힌 대상(선두 · 후방 …) 그대로.
        /// </summary>
        Unit PickAllyTarget(EnemyUnit e, EnemyTarget t)
        {
            if (t == EnemyTarget.AllParty || t == EnemyTarget.Self || t == EnemyTarget.AllFoes) return null;
            if (UsesIntent(e)) return PickByType(t);
            var alive = Allies.Where(a => a.Alive).ToList();
            if (alive.Count == 0) return null;
            if (e.Def.AimPercent > 0 && Rng.Next(100) < e.Def.AimPercent) return PickByType(e.Def.Aim);
            return Rng.Pick(alive);
        }

        Unit PickByType(EnemyTarget t)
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
                int eaten = 0;
                foreach (var minion in Enemies.Where(x => x.SummonedBy == e && x.Alive))
                {
                    eaten += minion.Hp;
                    minion.Hp = 0;
                    minion.Downed = true;
                }
                Log.Add(L.F("{0}: 2단계! 부른 원귀를 먹고 커짐 (차례마다 에너지 +{1})", e.Name, EnemyEnergyPerTurn * 2));
                if (eaten > 0) Heal(e, eaten);
                if (EnemyBrain == null) BuildEnemyDeck(e);
                SetNextIntent(e);
            }

            if (half && e.Disguise != null && !e.Redisguised)
            {
                e.Redisguised = true;
                Disguise(e);
                SetNextIntent(e);
            }
        }

        /// <summary>적 차례: 에너지를 받고, 골라 둔 카드를 차례로 낸다 (에너지 · 조건이 안 되면 건너뜀). 남은 손패는 버림.</summary>
        void EnemyTurn(EnemyUnit e)
        {
            BeforeEnemyActs(e);
            if (UsesIntent(e))
            {
                for (int i = 0; i < e.ActionsPerRound && State == BattleState.Running && e.Alive; i++)
                {
                    EnemyAct(e);
                    CheckBattleEnd();
                }
                return;
            }
            e.Energy = NextEnemyEnergy(e);
            e.PendingEnergy = 0;
            Log.Add(L.F("{0}: 차례 시작 (에너지 {1}, 카드 {2}장)", e.Name, e.Energy, e.Planned.Count));
            foreach (var a in e.Planned.ToList())
            {
                if (State != BattleState.Running || !e.Alive) break;
                if (!e.Hand.Contains(a) || a.Cost > e.Energy || !CanUse(e, a)) continue;
                e.Energy -= a.Cost;
                e.Hand.Remove(a);
                e.DiscardPile.Add(a);
                var intent = new EnemyIntent(a);
                intent.Target = PickAllyTarget(e, a.Target);
                DoEnemyAction(e, intent, a.Cost);
                CheckBattleEnd();
            }
            e.Planned.Clear();
            if (State == BattleState.Running && e.Alive) PlanEnemyCards(e);
        }

        /// <summary>시험용 EnemyBrain: 미리 정한 행동 1개를 하고 다음 행동을 정함.</summary>
        void EnemyAct(EnemyUnit e)
        {
            var intent = e.Intent;
            if (intent == null) { SetNextIntent(e); return; }
            // 노리던 대상이 쓰러졌으면 같은 방식으로 다시 고름
            if (intent.Target == null || intent.Target.Downed) intent.Target = PickAllyTarget(e, intent.Action.Target);
            DoEnemyAction(e, intent, -1);
            if (e.Alive) SetNextIntent(e);
        }

        void DoEnemyAction(EnemyUnit e, EnemyIntent intent, int cost)
        {
            var a = intent.Action;
            bool attack = HasDamage(a.Effects);
            if (attack && e.Has(Fx.AttackSeal))
            {
                Log.Add(L.F("{0}: 공격 봉인 — 「{1}」을 못 함", e.Name, a.Name));
                EmitBuff(e, "sealed", 0);
                return;
            }
            Log.Add($"{e.Name}: 「{a.Name}」" + (cost >= 0 ? L.F(" (에너지 {0})", cost) : "") + (intent.Target != null ? $" → {intent.Target.Name}" : ""));
            EmitAct(e, a.Name, attack, a.Range, intent.Target);
            foreach (var step in a.Effects)
            {
                if (e.Downed) break; // 반격 등으로 쓰러짐
                if (e.Has(Fx.HealSeal) && step.Op.StartsWith("heal")) { Log.Add($"  {e.Name}: 회복 봉인"); continue; }
                var watch = WatchStats();
                RunEnemyStep(e, intent, step);
                EmitStatChanges(watch);
            }
            if (attack && e.Has(Fx.Dazed)) e.FxVal[(int)Fx.Dazed]--; // 넋 나감: 공격할 때마다 1
        }

        List<Unit> PartyTargets(EnemyIntent intent)
        {
            if (intent.TargetType == EnemyTarget.AllParty) return Allies.Where(x => x.Alive).Cast<Unit>().ToList();
            // 도발: 한 명을 노리는 행동은 도발한 아군에게 (여럿이면 앞쪽)
            var taunt = Allies.Where(x => x.Alive && x.Has(Fx.Taunt)).OrderBy(x => x.Slot).FirstOrDefault();
            if (taunt != null && intent.Target != null && intent.Target.IsAlly) return new List<Unit> { taunt };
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
                    // 무작위 여러 번도 예고한 아군 1명에게만, 쓰러지면 남은 타격은 버림 (2026-12-16 정지원)
                    foreach (var t in PartyTargets(intent))
                        for (int h = 0; h < hits && t.Alive && e.Alive; h++)
                            DealDamage(e, t, dmg + e.PowerFor(a.Kind), a.Range, a.Kind);
                    break;
                }
                case "strip_block":
                    foreach (var t in PartyTargets(intent))
                    {
                        t.Block = 0; t.Shield = 0;
                        Log.Add(L.F("  {0}: 방어도 · 보호막이 모두 없어짐", t.Name));
                    }
                    break;
                case "drain_energy":
                    foreach (var t in PartyTargets(intent).OfType<AllyUnit>())
                    {
                        t.PendingEnergy -= V(0);
                        Log.Add(L.F("  {0}: 다음 차례 에너지 -{1}", t.Name, V(0)));
                    }
                    break;
                case "steal_gold":
                    e.StolenCoins += V(0);
                    Log.Add(L.F("  {0}: 엽전 {1}을 훔침 (모두 {2})", e.Name, V(0), e.StolenCoins));
                    break;
                case "flee":
                    e.Fled = true;
                    e.Downed = true;
                    CoinsStolen += e.StolenCoins;
                    Log.Add(L.F("  {0}: 엽전 {1}을 들고 도망침", e.Name, e.StolenCoins));
                    break;
                case "block_self": e.Block += V(0); Log.Add(L.F("  {0}: 방어도 +{1}", e.Name, V(0))); break;
                case "shield_self": GainShield(e, V(0)); Log.Add(L.F("  {0}: 보호막 +{1}", e.Name, V(0))); break;
                case "power_self": e.AddPower(a.Kind, V(0)); Log.Add($"  {e.Name}: {PowerName(a.Kind)} +{V(0)}"); break;
                case "heal_self": Heal(e, V(0)); break;
                case "block_allies": foreach (var f in foes) f.Block += V(0); Log.Add(L.F("  적 전체: 방어도 +{0}", V(0))); break;
                case "shield_allies": foreach (var f in foes) GainShield(f, V(0)); Log.Add(L.F("  적 전체: 보호막 +{0}", V(0))); break;
                case "power_allies": foreach (var f in foes) f.AddPower(a.Kind, V(0)); Log.Add(L.F("  적 전체: {0} +{1}", PowerName(a.Kind), V(0))); break;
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
                    Log.Add(L.F("  {0}: 체력 {1}로 부활", r.Name, r.Hp));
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

        static string PowerName(AttackKind k) => k == AttackKind.Physical ? L.T("공격력") : L.T("마법력");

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
                var minion = new EnemyUnit(nextUnitId++, def, nextEnemyOrder++, RollEnemyGear(def)) { SummonedBy = boss };
                if (Enemies.Any(x => x.Def.Tier != EnemyTier.Normal)) minion.Row = EnemyRow.Front; // 부른 원귀도 앞에서 지킴
                ApplyEnemyEquipment(minion);
                Enemies.Add(minion);
                SetNextIntent(minion);
                Log.Add(L.F("  {0}이(가) 나타남", minion.Name));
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
            e.MimicActions = db.Cards.Values.Where(c => c.OwnerCharacterId == ch.Id && !c.IsUltimate)
                .OrderBy(c => c.Id).Select(c => MimicAction(c, ch)).Where(x => x != null).ToList();
            if (EnemyBrain == null) BuildEnemyDeck(e);
            Log.Add(L.F("{0}: {1}(으)로 둔갑!", e.Name, ch.Name));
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
                EnemyId = "mimic", Name = c.Name, Target = target, Effects = steps, Cost = c.Cost, Copies = 2,
                Range = ch.Range, Kind = ch.Kind,
                EffectScriptText = string.Join(" ; ", steps),
            };
        }
    }
}
