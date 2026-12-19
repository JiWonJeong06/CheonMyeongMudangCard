using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    // 방장 → 손님: 전투 화면에 그릴 것. 손님 PC는 이걸로 「보기용 전투」를 다시 만든다 (계산은 방장만).
    // 적 카드는 낼 장수만 넣는다 (내용 · 대상은 숨김). 뽑을 더미는 순서를 숨긴다.

    [Serializable]
    public sealed class CardSnap
    {
        public int Id;
        public string Card;
        public int Sound = -1;
    }

    [Serializable]
    public sealed class UnitSnap
    {
        public int Id, Hp, Block, Shield, AttackPower, SpellPower, TempAttack, TempSpell;
        public bool Downed;
        public int[] FxVal = new int[0], FxRounds = new int[0], FxImmune = new int[0], FxImmuneRounds = new int[0];

        // 아군
        public string Character;
        public int Slot, Energy, KillsThisBattle, PendingEnergy, PowerOnAttack, ChosenBackBonus;
        public int AttacksPlayedThisTurn, NextAttackCostDown, NextAttackDamageUp, FirstTurnExtraDraw, FirstTurnAttackUp;
        public List<int> EnemiesAttackedThisTurn = new List<int>();
        public int Gauge, PassiveLevel, UltLevel, NextCardCostDown, RoleNow;
        public bool ComboThisTurn, Summon;
        public List<int> Beats = new List<int>();
        public int SummonSpeed, BonusHp, BonusSpeed, BonusResist;
        public List<string> PassiveKeys = new List<string>();
        public List<int> PassiveCounts = new List<int>();
        public List<string> Equipment = new List<string>();
        public List<CardSnap> Draw = new List<CardSnap>(), Hand = new List<CardSnap>(), Discard = new List<CardSnap>(),
                              Exhaust = new List<CardSnap>(), Powers = new List<CardSnap>();

        // 적
        public string Enemy;
        public int Order, Phase, ActionsPerRound, SummonedBy, StolenCoins;
        public bool Fled, Redisguised, HasIntent;
        public string Disguise;
        public int IntentTargetType, IntentTarget;
        public int Row, Planned; // 줄 · 다음 차례에 낼 카드 장수 (내용은 안 보냄)
        public List<string> Revealed = new List<string>(); // 심판: 앞에서부터 중첩 수만큼 낼 카드 이름
    }

    [Serializable]
    public sealed class BattleSnapshot
    {
        public int State, Round, CurrentActor, PendingDiscard, TurnIndex, CoinsStolen;
        public List<int> TurnOrder = new List<int>();
        public List<UnitSnap> Allies = new List<UnitSnap>();
        public List<UnitSnap> Enemies = new List<UnitSnap>();
        public List<string> Log = new List<string>();
        public int Nonce;
        public List<BattleEvent> Events = new List<BattleEvent>(); // 화면 연출용 최근 사건
    }

    public sealed partial class Battle
    {
        public const int SnapshotLogLines = 30;

        public BattleSnapshot Snapshot()
        {
            var s = new BattleSnapshot
            {
                State = (int)State, Round = Round, CurrentActor = CurrentActor?.UnitId ?? 0, PendingDiscard = PendingDiscard,
                TurnIndex = turnIndex, CoinsStolen = CoinsStolen,
                TurnOrder = turnOrder.Select(u => u.UnitId).ToList(),
                Log = Log.Skip(Math.Max(0, Log.Count - SnapshotLogLines)).ToList(),
                Nonce = Nonce,
                Events = Events.Skip(Math.Max(0, Events.Count - SnapshotEvents)).ToList(),
            };
            foreach (var a in Allies)
            {
                var u = Common(a);
                u.Character = a.Def.Id; u.Slot = a.Slot; u.Energy = a.Energy; u.KillsThisBattle = a.KillsThisBattle;
                u.PendingEnergy = a.PendingEnergy; u.PowerOnAttack = a.PowerOnAttack; u.ChosenBackBonus = a.ChosenBackBonus;
                u.AttacksPlayedThisTurn = a.AttacksPlayedThisTurn; u.NextAttackCostDown = a.NextAttackCostDown;
                u.NextAttackDamageUp = a.NextAttackDamageUp; u.FirstTurnExtraDraw = a.FirstTurnExtraDraw; u.FirstTurnAttackUp = a.FirstTurnAttackUp;
                u.EnemiesAttackedThisTurn = a.EnemiesAttackedThisTurn.ToList();
                u.Gauge = a.Gauge; u.PassiveLevel = a.PassiveLevel; u.UltLevel = a.UltLevel; u.NextCardCostDown = a.NextCardCostDown;
                u.RoleNow = (int)a.RoleNow; u.ComboThisTurn = a.ComboThisTurn; u.Summon = a.IsSummon; u.SummonSpeed = a.Speed;
                u.Beats = a.Beats.ToList();
                u.BonusHp = a.BonusHp; u.BonusSpeed = a.BonusSpeed; u.BonusResist = a.BonusResist;
                u.PassiveKeys = a.PassiveCount.Keys.ToList(); u.PassiveCounts = a.PassiveCount.Values.ToList();
                u.Equipment = a.Equipment.Select(e => e.Id).ToList();
                u.Draw = Cards(a.DrawPile.OrderBy(c => c.InstanceId)); // 뽑는 순서는 숨김
                u.Hand = Cards(a.Hand); u.Discard = Cards(a.DiscardPile); u.Exhaust = Cards(a.ExhaustPile); u.Powers = Cards(a.PowersInPlay);
                s.Allies.Add(u);
            }
            foreach (var e in Enemies)
            {
                var u = Common(e);
                u.Enemy = e.Def.Id; u.Order = e.Order; u.Phase = e.Phase; u.ActionsPerRound = e.ActionsPerRound;
                u.SummonedBy = e.SummonedBy?.UnitId ?? 0; u.StolenCoins = e.StolenCoins; u.Fled = e.Fled;
                u.Redisguised = e.Redisguised; u.Disguise = e.Disguise?.Id ?? "";
                u.Row = (int)e.Row; u.Planned = e.Planned.Count; u.Energy = e.Energy;
                u.Revealed = e.Planned.Take(e.Get(Fx.Judge)).Select(x => x.Name).ToList();
                u.Equipment = e.Equipment.Select(x => x.Id).ToList();
                u.HasIntent = e.Intent != null;
                if (e.Intent != null)
                {
                    u.IntentTargetType = (int)e.Intent.TargetType;
                    u.IntentTarget = e.Intent.Target?.UnitId ?? 0;
                }
                s.Enemies.Add(u);
            }
            return s;
        }

        static UnitSnap Common(Unit x) => new UnitSnap
        {
            Id = x.UnitId, Hp = x.Hp, Block = x.Block, Shield = x.Shield, AttackPower = x.AttackPower, SpellPower = x.SpellPower,
            TempAttack = x.TempAttack, TempSpell = x.TempSpell, Downed = x.Downed,
            FxVal = (int[])x.FxVal.Clone(), FxRounds = (int[])x.FxRounds.Clone(),
            FxImmune = (int[])x.FxImmune.Clone(), FxImmuneRounds = (int[])x.FxImmuneRounds.Clone(),
        };

        static List<CardSnap> Cards(IEnumerable<CardInstance> cards) =>
            cards.Select(c => new CardSnap { Id = c.InstanceId, Card = c.Def.Id, Sound = c.Sound }).ToList();

        /// <summary>보기용 전투 (손님 PC). 명령은 넣지 말 것: 계산은 방장만 한다. 모양이 이상하면 예외.</summary>
        public static Battle FromSnapshot(GameDatabase db, BattleSnapshot s) => new Battle(db, s);

        Battle(GameDatabase db, BattleSnapshot s)
        {
            this.db = db;
            Rng = new Rng(1);
            EnemyBrain = _ => null;
            IsMirror = true;
            Nonce = s.Nonce;
            if (s.Events != null) { Events.AddRange(s.Events); eventSeq = Events.Count > 0 ? Events[Events.Count - 1].Seq : 0; }
            foreach (var u in s.Allies)
            {
                var equipment = u.Equipment.Select(id => db.GetEquipment(id) ?? throw new System.ArgumentException(id)).ToList();
                var a = u.Summon ? new AllyUnit(u.Id, SummonDef(u.SummonSpeed), u.Slot, Math.Max(1, u.Hp)) { IsSummon = true }
                                 : new AllyUnit(u.Id, db.Characters[u.Character], u.Slot, Math.Max(1, u.Hp), equipment, u.BonusHp, u.BonusSpeed, u.BonusResist);
                Fill(a, u);
                a.Energy = u.Energy; a.KillsThisBattle = u.KillsThisBattle; a.PendingEnergy = u.PendingEnergy;
                a.PowerOnAttack = u.PowerOnAttack; a.ChosenBackBonus = u.ChosenBackBonus; a.AttacksPlayedThisTurn = u.AttacksPlayedThisTurn;
                a.NextAttackCostDown = u.NextAttackCostDown; a.NextAttackDamageUp = u.NextAttackDamageUp;
                a.FirstTurnExtraDraw = u.FirstTurnExtraDraw; a.FirstTurnAttackUp = u.FirstTurnAttackUp;
                foreach (var id in u.EnemiesAttackedThisTurn) a.EnemiesAttackedThisTurn.Add(id);
                SetSkills(a, u.PassiveLevel, u.UltLevel);
                a.Gauge = u.Gauge; a.NextCardCostDown = u.NextCardCostDown; a.RoleNow = (ClassRole)u.RoleNow; a.ComboThisTurn = u.ComboThisTurn;
                if (u.Beats != null) a.Beats.AddRange(u.Beats);
                if (u.PassiveKeys != null && u.PassiveCounts != null)
                    for (int i = 0; i < Math.Min(u.PassiveKeys.Count, u.PassiveCounts.Count); i++) a.PassiveCount[u.PassiveKeys[i]] = u.PassiveCounts[i];
                AddCards(db, a.DrawPile, u.Draw); AddCards(db, a.Hand, u.Hand); AddCards(db, a.DiscardPile, u.Discard);
                AddCards(db, a.ExhaustPile, u.Exhaust); AddCards(db, a.PowersInPlay, u.Powers);
                Allies.Add(a);
            }
            foreach (var u in s.Enemies)
            {
                var gear = (u.Equipment ?? new List<string>()).Select(id => db.GetEquipment(id) ?? throw new System.ArgumentException(id)).ToList();
                var e = new EnemyUnit(u.Id, db.Enemies[u.Enemy], u.Order, gear);
                e.Row = (EnemyRow)u.Row; e.Energy = u.Energy;
                for (int i = 0; i < u.Planned; i++)
                    e.Planned.Add(new EnemyActionDef { Name = u.Revealed != null && i < u.Revealed.Count ? u.Revealed[i] : "?", Effects = new List<EffectStep>() });
                Fill(e, u);
                e.Phase = u.Phase; e.ActionsPerRound = u.ActionsPerRound; e.StolenCoins = u.StolenCoins; e.Fled = u.Fled;
                e.Redisguised = u.Redisguised;
                e.Disguise = string.IsNullOrEmpty(u.Disguise) ? null : db.Characters[u.Disguise];
                Enemies.Add(e);
            }
            // 서로 가리키는 것은 다 만든 뒤에 잇기
            foreach (var u in s.Allies.Concat(s.Enemies))
            {
                var x = FindUnit(u.Id);
                if (x is EnemyUnit e)
                {
                    e.SummonedBy = u.SummonedBy != 0 ? FindUnit(u.SummonedBy) as EnemyUnit : null;
                    if (u.HasIntent)
                    {
                        // 내용은 모름: 이름 「?」 + 대상 힌트만
                        e.Intent = new EnemyIntent(new EnemyActionDef { Name = "?", Target = (EnemyTarget)u.IntentTargetType, Effects = new List<EffectStep>() })
                        {
                            Target = u.IntentTarget != 0 ? FindUnit(u.IntentTarget) : null,
                        };
                    }
                }
            }
            State = (BattleState)s.State;
            Round = s.Round;
            CurrentActor = s.CurrentActor != 0 ? FindUnit(s.CurrentActor) : null;
            PendingDiscard = s.PendingDiscard;
            turnOrder = s.TurnOrder.Select(FindUnit).Where(u => u != null).ToList();
            turnIndex = s.TurnIndex;
            CoinsStolen = s.CoinsStolen;
            Log.AddRange(s.Log);
        }

        /// <summary>손님 PC의 보기용 전투면 true (명령을 넣으면 안 됨).</summary>
        public bool IsMirror { get; }

        static void Fill(Unit x, UnitSnap u)
        {
            x.Hp = u.Hp; x.Block = u.Block; x.Shield = u.Shield; x.AttackPower = u.AttackPower; x.SpellPower = u.SpellPower;
            x.TempAttack = u.TempAttack; x.TempSpell = u.TempSpell; x.Downed = u.Downed;
            void Copy(int[] from, int[] to) { if (from != null) Array.Copy(from, to, Math.Min(from.Length, to.Length)); }
            Copy(u.FxVal, x.FxVal); Copy(u.FxRounds, x.FxRounds); Copy(u.FxImmune, x.FxImmune); Copy(u.FxImmuneRounds, x.FxImmuneRounds);
        }

        static void AddCards(GameDatabase db, List<CardInstance> list, List<CardSnap> cards)
        {
            foreach (var c in cards) list.Add(new CardInstance(c.Id, db.GetCard(c.Card) ?? throw new ArgumentException("없는 카드 " + c.Card)) { Sound = c.Sound });
        }
    }
}
