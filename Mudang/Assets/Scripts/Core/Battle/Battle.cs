using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    public enum BattleState { Running, Won, Lost }

    /// <summary>전투에 들어가는 아군 한 명. 체력 · 덱은 한 판 진행(Run)이 들고 있다가 넘긴다.</summary>
    public sealed class AllySetup
    {
        public string CharacterId;
        public int Slot;              // 0 = 앞, 1 = 가운데, 2 = 뒤
        public int Hp;                // 체력은 전투가 끝나도 이어진다
        public List<string> DeckCardIds;
        public List<EquipmentDef> Equipment = new List<EquipmentDef>();
        public int PassiveLevel, UltLevel; // 신내림 단계 (0 · 1 · 2). Shin이 있으면 Shin 값을 씀
        public ShinLevels Shin;            // 신내림 (공통 트리 + 패시브 · 궁극기). null = 모두 0
    }

    /// <summary>
    /// 전투 하나의 규칙 계산부. 화면 · 네트워크와 상관없이 「명령」만 받아 처리한다.
    /// 명령 = PlayCard(누가, 어떤 카드를, 누구에게) / EndTurn / Discard.
    /// 멀티에서는 손님이 이 명령을 방장에게 보내고, 방장이 이 클래스로 확인 · 처리한다.
    /// 명령이 잘못되면 이유(글)를 돌려주고 아무것도 바꾸지 않는다. 성공하면 null.
    /// </summary>
    public sealed partial class Battle
    {
        public readonly List<AllyUnit> Allies = new List<AllyUnit>();
        public readonly List<EnemyUnit> Enemies = new List<EnemyUnit>();
        public readonly List<string> Log = new List<string>();
        public readonly Rng Rng;

        /// <summary>
        /// 시험용: 적이 카드 대신 이 행동 1개를 한다 (차례마다 ActionsPerRound번). null이면 진짜 규칙 (덱 · 손패 · 에너지).
        /// </summary>
        public Func<EnemyUnit, EnemyIntent> EnemyBrain;

        /// <summary>이 전투에서 도망친 적이 가져간 돈 (판 진행에서 뺀다).</summary>
        public int JadeStolen { get; private set; }

        readonly GameDatabase db;

        public BattleState State { get; private set; } = BattleState.Running;

        /// <summary>몇 번째 바퀴인지 (모든 아군 · 적이 한 번씩 움직이면 한 바퀴).</summary>
        public int Round { get; private set; }

        public Unit CurrentActor { get; private set; }

        /// <summary>「손패 N장 버리기」처럼 고르기를 기다리는 중이면 버릴 장수, 아니면 0.</summary>
        public int PendingDiscard { get; private set; }

        List<Unit> turnOrder = new List<Unit>();
        int turnIndex;
        int nextCardId = 1;
        int nextUnitId = 1;

        /// <summary>몇 층 전투인지 (적 장비를 정함). 0 = 장비 없음 (시험).</summary>
        public readonly int Floor;

        public Battle(GameDatabase db, IList<AllySetup> allies, IList<string> enemyIds, int seed, int floor = 0)
        {
            this.db = db;
            Rng = new Rng(seed);
            soundRng = new Rng(unchecked(seed * 31 + 7));
            Nonce = new System.Random().Next(1, int.MaxValue); // 규칙 계산(Rng)과 따로
            Floor = floor;
            foreach (var a in allies.OrderBy(a => a.Slot))
            {
                var shin = a.Shin != null ? db.CleanShin(a.Shin) : null;
                var ally = new AllyUnit(nextUnitId++, db.Characters[a.CharacterId], a.Slot, a.Hp, a.Equipment,
                                        db.ShinValue(shin, "hp"), db.ShinValue(shin, "speed"), db.ShinValue(shin, "resist"));
                SetSkills(ally, shin?.Passive ?? a.PassiveLevel, shin?.Ult ?? a.UltLevel);
                if (shin != null) shinStart[ally] = (db.ShinValue(shin, "power"), db.ShinValue(shin, "energy"), db.ShinValue(shin, "block"));
                foreach (var id in a.DeckCardIds) ally.DrawPile.Add(new CardInstance(nextCardId++, db.GetCard(id)));
                Rng.Shuffle(ally.DrawPile);
                Allies.Add(ally);
            }
            int order = 0;
            foreach (var id in WithEscorts(enemyIds)) Enemies.Add(new EnemyUnit(nextUnitId++, db.Enemies[id], order++, RollEnemyGear(db.Enemies[id])));
            // 엘리트 · 보스 전투 (2026-12-16 정지원): 엘리트 · 보스는 뒷줄, 지키는 원귀는 앞줄
            if (Enemies.Any(e => e.Def.Tier != EnemyTier.Normal) && Enemies.Any(e => e.Def.Tier == EnemyTier.Normal))
                foreach (var e in Enemies) e.Row = e.Def.Tier == EnemyTier.Normal ? EnemyRow.Front : EnemyRow.Back;
            nextEnemyOrder = order;
        }

        int nextEnemyOrder;

        public IEnumerable<Unit> AllUnits => Allies.Cast<Unit>().Concat(Enemies);
        public IReadOnlyList<Unit> TurnOrder => turnOrder;

        /// <summary>이번 바퀴에서 몇 번째 칸이 움직이는 중인지 (TurnOrder의 위치).</summary>
        public int TurnIndex => turnIndex;

        public Unit FindUnit(int unitId) => AllUnits.FirstOrDefault(u => u.UnitId == unitId);

        /// <summary>전투 시작: 적의 첫 행동을 정하고, 첫 아군 차례까지 진행한다.</summary>
        public void Start()
        {
            foreach (var a in Allies) { ApplyEquipmentAtStart(a); ApplyShinAtStart(a); }
            foreach (var e in Enemies) ApplyEnemyEquipment(e);
            foreach (var e in Enemies) if (IsMimic(e)) Disguise(e);
            foreach (var e in Enemies) SetNextIntent(e);
            PassivesBeforeFirstRound();
            BeginRound();
            PassivesAfterFirstRound();
            AdvanceToNextActor();
        }

        // ================= 명령 =================

        /// <summary>장비 효과 중 전투 시작에 걸리는 것.</summary>
        /// <summary>신내림: 전투 시작에 공격력/마법력 · 첫 차례 에너지 · 시작 방어도 (보호막으로 주면 첫 바퀴에 방어도).</summary>
        readonly Dictionary<AllyUnit, (int power, int energy, int block)> shinStart = new Dictionary<AllyUnit, (int, int, int)>();

        void ApplyShinAtStart(AllyUnit a)
        {
            if (a.Downed || !shinStart.TryGetValue(a, out var s)) return;
            if (s.power != 0) a.AddPower(a.Kind, s.power);
            a.PendingEnergy += s.energy;
            a.Shield += s.block;
        }

        void ApplyEquipmentAtStart(AllyUnit a)
        {
            if (a.Downed || a.Equipment.Count == 0) return;
            int power = EquipStats.Sum(a.Equipment, "power");
            if (power != 0) a.AddPower(a.Kind, power);
            a.Shield += EquipStats.Sum(a.Equipment, "shield_start");
            a.PendingEnergy += EquipStats.Sum(a.Equipment, "energy_start");
            a.FirstTurnExtraDraw += EquipStats.Sum(a.Equipment, "draw_start");
            a.FirstTurnAttackUp += EquipStats.Sum(a.Equipment, "first_attack_up");
        }

        /// <summary>
        /// 엘리트 · 보스 전투 (2026-12-16 정지원): 엘리트나 보스 혼자면 앞 · 가운데에 지키는 원귀 2마리를 붙임 (이 층 일반 전투에 나오는 원귀 중 무작위).
        /// 층을 모르면 (시험) 그대로.
        /// </summary>
        IList<string> WithEscorts(IList<string> ids)
        {
            if (Floor <= 0 || ids.Count != 1 || !db.Enemies.TryGetValue(ids[0], out var only) || only.Tier == EnemyTier.Normal) return ids;
            var pool = db.Encounters.Where(x => x.Kind == NodeType.Battle && Floor >= x.MinFloor && Floor <= x.MaxFloor)
                         .SelectMany(x => x.EnemyIds).Distinct()
                         .Where(id => db.Enemies.TryGetValue(id, out var d) && d.Group != null && d.Group.StartsWith("원귀")).ToList();
            if (pool.Count == 0) pool = SummonPool().Select(d => d.Id).ToList();
            if (pool.Count == 0) return ids;
            return new List<string> { Rng.Pick(pool), Rng.Pick(pool), ids[0] };
        }

        // ================= 적 장비 (2026-12-16 정지원: 적도 진짜 장비를 낌, 개수 · 등급은 임시) =================

        static readonly string[] EnemyGearOps = { "max_hp", "speed", "resist", "power", "shield_start", "energy_start", "draw_start" };

        /// <summary>
        /// 「임시」 층에 따라 적 장비: 일반 적은 (10 + 층×4)% 확률로 1개 (최대 60%), 엘리트 1개 (9층부터 2개), 보스 2개.
        /// 1~5층은 일반 등급만, 6층부터 희귀, 12층부터 영웅까지. 6층부터 30% · 12층부터 50%로 한 등급 강화. 같은 종류는 하나만.
        /// </summary>
        List<EquipmentDef> RollEnemyGear(EnemyDef d)
        {
            var gear = new List<EquipmentDef>();
            if (Floor <= 0) return gear;
            int count = d.Tier == EnemyTier.Boss ? 2 : d.Tier == EnemyTier.Elite ? (Floor >= 9 ? 2 : 1)
                      : Rng.Next(100) < Math.Min(60, 10 + Floor * 4) ? 1 : 0;
            var maxGrade = Floor >= 12 ? Rarity.Epic : Floor >= 6 ? Rarity.Rare : Rarity.Common;
            var pool = db.Equipment.Values.Where(x => x.BaseId == x.Id && x.Grade <= maxGrade
                                                      && x.Effects.Any(s => EnemyGearOps.Contains(s.Op))).ToList();
            for (int i = 0; i < count; i++)
            {
                var left = pool.Where(x => gear.All(g => g.Slot != x.Slot)).ToList();
                if (left.Count == 0) break;
                var item = Rng.Pick(left);
                int up = Floor >= 12 ? 50 : Floor >= 6 ? 30 : 0;
                if (item.Next != null && Rng.Next(100) < up) item = item.Next;
                gear.Add(item);
            }
            return gear;
        }

        void ApplyEnemyEquipment(EnemyUnit e)
        {
            if (e.Downed || e.Equipment.Count == 0) return;
            int power = EquipStats.Sum(e.Equipment, "power");
            if (power != 0) { e.AttackPower += power; e.SpellPower += power; }
            e.Shield += EquipStats.Sum(e.Equipment, "shield_start");
            e.PendingEnergy += EquipStats.Sum(e.Equipment, "energy_start");
            e.ExtraDraw += EquipStats.Sum(e.Equipment, "draw_start");
            Log.Add(L.F("{0}: 장비 {1}", e.Name, string.Join(", ", e.Equipment.Select(x => x.Name))));
        }

        public string PlayCard(int actorUnitId, int cardInstanceId, int? targetUnitId = null)
        {
            if (!CanAct(actorUnitId, out var ally, out var error)) return error;
            if (PendingDiscard > 0) return L.F("먼저 손패 {0}장을 버려야 함", PendingDiscard);

            var card = ally.Hand.FirstOrDefault(c => c.InstanceId == cardInstanceId);
            if (card == null) return L.T("손패에 없는 카드");
            bool ult = card.Def.IsUltimate;
            var why = CantPlay(ally, card);
            if (why != null) return why;
            int cost = CostOf(ally, card);

            Unit chosen = null;
            if (NeedsChosenTarget(card.Def.Target))
            {
                if (targetUnitId == null) return L.T("대상을 골라야 함");
                chosen = FindUnit(targetUnitId.Value);
                var targetError = CheckChosenTarget(ally, card.Def.Target, chosen);
                if (targetError != null) return targetError;
            }

            // ---- 여기부터 실제로 바뀜 ----
            ally.Energy -= cost;
            ally.Hand.Remove(card);
            if (!ult && card.Def.Cost > 0 && ally.NextCardCostDown > 0) ally.NextCardCostDown = 0;
            bool isAttack = card.Def.Type == CardType.Attack;
            if (isAttack)
            {
                ally.AttacksPlayedThisTurn++;
                if (ally.NextAttackCostDown > 0) ally.NextAttackCostDown = 0;
            }
            Log.Add(L.F("{0}: 「{1}」 (에너지 {2})", ally.Name, card.Def.Name, cost) + (chosen != null ? $" → {chosen.Name}" : ""));

            EmitAct(ally, card.Def.Name, HasDamage(card.Def.Effects), ally.Range, chosen);
            var combo = ult ? null : PushBeat(ally, card);
            if (combo != null)
            {
                ally.ComboThisTurn = true;
                comboPercent = ComboPercent;
                Log.Add(L.F("  콤보! 「{0}」 — 수치 {1}%", combo.Name, comboPercent));
                EmitBuff(ally, "combo", db.Combos.IndexOf(combo));
            }
            cardHit = false; cardHealed = false; resolvingCard = true;
            ResolveCard(ally, card, chosen);
            resolvingCard = false;
            comboPercent = 100;

            // 궁극기 게이지: 카드 한 장마다 (비용 + 2), 직업군 몫 +5 (공격 = 적을 때림, 지원 = 회복함). 궁극기를 쓰면 0
            if (ult) ally.Gauge = 0;
            else
            {
                int gain = cost + GaugePerCard + (combo != null ? GaugeCombo : 0);
                if (ally.RoleNow == ClassRole.Attack && cardHit) gain += GaugeRoleBonus;
                if (ally.RoleNow == ClassRole.Support && cardHealed) gain += GaugeRoleBonus;
                AddGauge(ally, gain);
            }

            if (isAttack)
            {
                ally.NextAttackDamageUp = 0;
                if (ally.PowerOnAttack > 0) ally.AddPower(ally.Kind, ally.PowerOnAttack);
            }

            if (combo != null && ally.Alive) OnCombo(ally);
            if (ult) ally.ExhaustPile.Add(card);
            else if (card.Def.Type == CardType.Power) ally.PowersInPlay.Add(card);
            else if (card.Def.Exhaust) ally.ExhaustPile.Add(card);
            else ally.DiscardPile.Add(card);

            if (PendingDiscard > 0 && ally.Hand.Count <= PendingDiscard)
            {
                // 버릴 카드가 모자라면 고를 것 없이 전부 버림
                ally.DiscardPile.AddRange(ally.Hand);
                ally.Hand.Clear();
                PendingDiscard = 0;
            }

            // 출혈: 공격한 뒤 중첩만큼 피해
            if (State == BattleState.Running && HasDamage(card.Def.Effects)) DotTick(ally, Fx.Bleed);

            CheckBattleEnd();
            if (State == BattleState.Running && ally.Downed) FinishAllyTurn(ally);
            return null;
        }

        public string Discard(int actorUnitId, IList<int> cardInstanceIds)
        {
            if (!CanAct(actorUnitId, out var ally, out var error)) return error;
            if (PendingDiscard == 0) return L.T("지금은 버릴 차례가 아님");
            if (cardInstanceIds.Count != PendingDiscard) return L.F("{0}장을 골라야 함", PendingDiscard);
            var cards = new List<CardInstance>();
            foreach (var id in cardInstanceIds.Distinct())
            {
                var c = ally.Hand.FirstOrDefault(h => h.InstanceId == id);
                if (c == null) return L.T("손패에 없는 카드");
                cards.Add(c);
            }
            if (cards.Count != PendingDiscard) return L.T("같은 카드를 두 번 고름");
            foreach (var c in cards) { ally.Hand.Remove(c); ally.DiscardPile.Add(c); }
            PendingDiscard = 0;
            return null;
        }

        public string EndTurn(int actorUnitId)
        {
            if (!CanAct(actorUnitId, out var ally, out var error)) return error;
            if (PendingDiscard > 0) return L.F("먼저 손패 {0}장을 버려야 함", PendingDiscard);

            Log.Add(L.F("{0}: 차례 끝", ally.Name));
            DotTick(ally, Fx.Burn); // 화상: 차례 끝에
            FinishAllyTurn(ally);
            return null;
        }

        /// <summary>차례 정리 (끝내기 · 차례 중에 쓰러짐): 남은 손패는 버린 카드 더미로, 다음 행동으로.</summary>
        void FinishAllyTurn(AllyUnit ally)
        {
            ally.Hand.RemoveAll(c => c.Def.IsUltimate); // 궁극기 카드는 버리지 않고 다음 차례에 다시 손패로
            ally.DiscardPile.AddRange(ally.Hand);
            ally.Hand.Clear();
            ally.AttacksPlayedThisTurn = 0;
            ally.NextAttackCostDown = 0;
            ally.NextAttackDamageUp = 0;
            ally.EnemiesAttackedThisTurn.Clear();
            ally.ComboThisTurn = false;
            ally.Beats.Clear();
            PendingDiscard = 0;
            if (State == BattleState.Running) AdvanceToNextActor();
        }

        /// <summary>이 카드를 지금 낼 수 없는 이유 (에너지 · 봉인 · 궁극기 조건). 낼 수 있으면 null. 화면도 이걸로 어둡게 함.</summary>
        public string CantPlay(AllyUnit ally, CardInstance card)
        {
            if (card.Def.IsUltimate && !ally.GaugeFull) return L.T("궁극기 게이지가 아직 차지 않음");
            if (card.Def.IsUltimate && card.Def.Effects.Any(s => s.Op == "need_combo") && !ally.ComboThisTurn) return L.T("이번 차례에 콤보를 먼저 성공해야 함");
            int cost = CostOf(ally, card);
            if (cost > ally.Energy) return L.F("에너지 부족 (필요 {0}, 있음 {1})", cost, ally.Energy);
            if (ally.Has(Fx.AttackSeal) && IsAttackCard(card.Def)) return L.T("공격 봉인: 공격 카드를 쓸 수 없음");
            if (ally.Has(Fx.HealSeal) && IsHealCard(card.Def.Effects)) return L.T("회복 봉인: 회복 · 재생 카드를 쓸 수 없음");
            return null;
        }

        /// <summary>이 카드를 지금 낼 때 드는 에너지.</summary>
        public int CostOf(AllyUnit ally, CardInstance card)
        {
            if (card.Def.IsUltimate) return 0;
            int cost = card.Def.Cost;
            if (card.Def.Type == CardType.Attack) cost -= ally.NextAttackCostDown;
            cost -= ally.NextCardCostDown;
            return Math.Max(0, cost);
        }

        bool CanAct(int actorUnitId, out AllyUnit ally, out string error)
        {
            ally = null; error = null;
            if (State != BattleState.Running) { error = L.T("전투가 끝남"); return false; }
            if (CurrentActor == null || CurrentActor.UnitId != actorUnitId) { error = L.T("지금은 이 캐릭터의 차례가 아님"); return false; }
            ally = CurrentActor as AllyUnit;
            if (ally == null) { error = L.T("적의 차례"); return false; }
            return true;
        }

        static bool NeedsChosenTarget(CardTarget t) =>
            t == CardTarget.Chosen || t == CardTarget.ChosenAlly || t == CardTarget.DownedAlly;

        string CheckChosenTarget(AllyUnit actor, CardTarget t, Unit target)
        {
            if (target == null) return L.T("없는 대상");
            switch (t)
            {
                case CardTarget.Chosen:
                    return !target.IsAlly && target.Alive ? null : L.T("살아 있는 적을 골라야 함");
                case CardTarget.ChosenAlly:
                    return target.IsAlly && target.Alive ? null : L.T("살아 있는 아군을 골라야 함");
                case CardTarget.DownedAlly:
                    return target.IsAlly && target.Downed ? null : L.T("쓰러진 아군을 골라야 함");
            }
            return null;
        }

        // ================= 차례 진행 =================

        /// <summary>
        /// 행동 순서: 지금 속도(CurSpeed: 기절 0 · 속도 증가 · 감소) 높은 순. 같으면 아군 먼저, 아군끼리는 진형 앞 → 뒤, 적끼리는 앞줄 → 뒷줄 → 나온 순서.
        /// </summary>
        public static int CompareTurnOrder(Unit a, Unit b)
        {
            if (a.CurSpeed != b.CurSpeed) return b.CurSpeed.CompareTo(a.CurSpeed);
            if (a.IsAlly != b.IsAlly) return a.IsAlly ? -1 : 1;
            if (a is AllyUnit aa && b is AllyUnit ab) return aa.Slot.CompareTo(ab.Slot);
            var ea = (EnemyUnit)a; var eb = (EnemyUnit)b;
            if (ea.Row != eb.Row) return ea.Row == EnemyRow.Front ? -1 : 1;
            return ea.Order.CompareTo(eb.Order);
        }

        void BeginRound()
        {
            Round++;
            // 새 바퀴: 모두의 방어도가 사라지고 보호막이 방어도로 바뀐다 (더해지지 않음, 한 바퀴 동안 유지. 보강이면 남음)
            RoundFxBeforeOrder();
            turnOrder = AllUnits.ToList();
            turnOrder.Sort(CompareTurnOrder);
            RoundFxAfterOrder();
            PassivesAtRoundStart();
            turnIndex = -1;
            Log.Add(L.F("── {0}번째 바퀴 ──", Round));
        }

        void AdvanceToNextActor()
        {
            CurrentActor = null;
            while (State == BattleState.Running)
            {
                turnIndex++;
                if (turnIndex >= turnOrder.Count)
                {
                    BeginRound();
                    continue;
                }
                var actor = turnOrder[turnIndex];
                if (actor.Downed) continue;

                CurrentActor = actor;
                if (!StartTurn(actor)) continue; // 독으로 쓰러짐
                if (actor is EnemyUnit enemy)
                {
                    EnemyTurn(enemy);
                    if (State == BattleState.Running) DotTick(enemy, Fx.Burn); // 화상: 차례 끝에
                    continue;
                }
                if (actor.Downed) continue;
                if (actor is AllyUnit summon && summon.IsSummon)
                {
                    SnakeAct(summon);
                    if (State == BattleState.Running) DotTick(summon, Fx.Burn);
                    continue;
                }
                return; // 아군 차례: 명령을 기다림
            }
            CurrentActor = null;
        }

        /// <summary>차례 시작. 독으로 쓰러지면 false.</summary>
        bool StartTurn(Unit u)
        {
            // 방어도 · 보호막은 내 차례가 아니라 새 바퀴가 시작될 때 바뀜 (BeginRound, 2026-12-14 정지원)
            u.Undying = false;
            u.Counter = 0;
            foreach (var a in Allies) if (a.CoveredBy == u) a.CoveredBy = null;

            DotTick(u, Fx.Poison); // 독: 차례 시작에
            if (u.Downed || State != BattleState.Running) return false;
            if (u.Regen > 0) Heal(u, u.Regen);
            OnTurnStart(u);

            if (u is AllyUnit ally)
            {
                ally.Energy = Math.Max(0, Math.Min(ally.Def.EnergyMax, ally.Energy + ally.Def.EnergyPerTurn + ally.PendingEnergy));
                ally.PendingEnergy = 0;
                Draw(ally, ally.Def.HandSize + ally.FirstTurnExtraDraw);
                ally.FirstTurnExtraDraw = 0;
                ally.NextAttackDamageUp += ally.FirstTurnAttackUp;
                ally.FirstTurnAttackUp = 0;
                OfferUltimate(ally);
                Log.Add(L.F("{0}: 차례 시작 (에너지 {1}, 손패 {2})", ally.Name, ally.Energy, ally.Hand.Count));
            }
            return true;
        }

        public void Draw(AllyUnit ally, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (ally.DrawPile.Count == 0)
                {
                    if (ally.DiscardPile.Count == 0) return;
                    ally.DrawPile.AddRange(ally.DiscardPile);
                    ally.DiscardPile.Clear();
                    Rng.Shuffle(ally.DrawPile);
                }
                var card = ally.DrawPile[ally.DrawPile.Count - 1];
                ally.DrawPile.RemoveAt(ally.DrawPile.Count - 1);
                card.Sound = RollSound(); // 뽑을 때마다 장단 소리
                ally.Hand.Add(card);
            }
        }

        // ================= 끝 =================

        void CheckBattleEnd()
        {
            if (State != BattleState.Running) return;
            if (Enemies.All(e => e.Downed))
            {
                State = BattleState.Won;
                CurrentActor = null;
                Allies.RemoveAll(a => a.IsSummon); // 소환한 아군은 전투가 끝나면 사라짐
                // 전투를 이기면 쓰러진 아군은 체력 30%로 부활
                foreach (var a in Allies.Where(a => a.Downed))
                {
                    a.Downed = false;
                    a.Hp = Math.Max(1, Percent(a.MaxHp, 30));
                }
                Log.Add(L.F("승리 ({0}바퀴, 성적 {1})", Round, Grade));
            }
            else if (Allies.Where(a => !a.IsSummon).All(a => a.Downed))
            {
                State = BattleState.Lost;
                CurrentActor = null;
                Log.Add(L.T("전멸"));
            }
        }

        /// <summary>성적: 3바퀴 이내 S, 6 이내 A, 9 이내 B, 넘으면 C, 지면 F.</summary>
        public string Grade =>
            State == BattleState.Lost ? "F" :
            State != BattleState.Won ? "-" :
            Round <= 3 ? "S" : Round <= 6 ? "A" : Round <= 9 ? "B" : "C";

        public static int Percent(int value, int percent) =>
            (int)Math.Round(value * percent / 100.0, MidpointRounding.AwayFromZero);
    }
}
