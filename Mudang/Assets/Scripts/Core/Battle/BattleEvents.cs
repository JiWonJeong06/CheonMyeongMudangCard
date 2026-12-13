using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    public enum BattleEventType { Act, Hit, Heal, Buff, Revive }

    /// <summary>
    /// 화면 연출용 사건 기록 (규칙에는 쓰지 않음). 카드 · 적 행동 하나 = Act 하나 + 그 뒤의 Hit · Heal · Buff.
    /// 멀티: 판 모습(BattleSnapshot)에 최근 사건이 실려 가서 손님 PC도 같은 연출을 본다.
    /// </summary>
    [Serializable]
    public sealed class BattleEvent
    {
        public int Seq;
        public int Type;          // BattleEventType
        public int Actor;         // Act · Hit: 하는 쪽 UnitId
        public int Target;        // Hit · Heal · Buff · Revive: 받는 쪽 (Act: 고른 대상, 없으면 0)
        public int Amount;        // Hit: 깎인 체력 / Heal: 회복량 / Buff: 늘어난 양
        public int Blocked;       // Hit: 방어도가 막은 양
        public int HpAfter;
        public bool Killed;       // Hit: 이 공격으로 쓰러짐
        public bool Attack;       // Act: 피해를 주는 행동인지
        public int Range;         // Act: AttackRange (근거리면 걸어가서 때림)
        public string Text;       // Act: 카드 · 행동 이름 / Buff: 종류 (block, shield, attack, spell, counter, undying, cover, energy, regen, energy_down)

        public BattleEventType Kind => (BattleEventType)Type;
    }

    public sealed partial class Battle
    {
        public const int MaxEvents = 200, SnapshotEvents = 80;

        /// <summary>최근 사건 (오래된 것은 지움). Seq는 전투마다 1부터 늘어남.</summary>
        public readonly List<BattleEvent> Events = new List<BattleEvent>();

        /// <summary>전투마다 다른 번호. 화면이 「새 전투」인지 알아보는 데 씀.</summary>
        public int Nonce { get; private set; }

        int eventSeq;

        void Emit(BattleEvent e)
        {
            e.Seq = ++eventSeq;
            Events.Add(e);
            if (Events.Count > MaxEvents) Events.RemoveRange(0, Events.Count - MaxEvents);
        }

        void EmitAct(Unit actor, string name, bool attack, AttackRange range, Unit target) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Act, Actor = actor.UnitId, Target = target?.UnitId ?? 0,
                                   Attack = attack, Range = (int)range, Text = name });

        void EmitHit(Unit source, Unit target, int blocked, int hpLost, bool killed) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Hit, Actor = source.UnitId, Target = target.UnitId,
                                   Amount = hpLost, Blocked = blocked, HpAfter = target.Hp, Killed = killed });

        void EmitHeal(Unit target, int amount) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Heal, Target = target.UnitId, Amount = amount, HpAfter = target.Hp });

        void EmitRevive(Unit target) =>
            Emit(new BattleEvent { Type = (int)BattleEventType.Revive, Target = target.UnitId, HpAfter = target.Hp });

        // ---- 좋은 효과 (방어도 · 보호막 · 힘 …) 는 효과 하나 전후의 값을 비교해서 기록 ----

        struct UnitStats
        {
            public int Block, Shield, Attack, Spell, Counter, PendingEnergy, Regen;
            public bool Undying, Covered;
        }

        Dictionary<int, UnitStats> WatchStats()
        {
            var d = new Dictionary<int, UnitStats>();
            foreach (var u in AllUnits) d[u.UnitId] = Stats(u);
            return d;
        }

        static UnitStats Stats(Unit u)
        {
            var s = new UnitStats
            {
                Block = u.Block, Shield = u.Shield, Attack = u.AttackPower, Spell = u.SpellPower, Counter = u.Counter,
                Undying = u.Undying, Covered = u.CoveredBy != null,
            };
            if (u is AllyUnit a) { s.PendingEnergy = a.PendingEnergy; s.Regen = a.Regen; }
            return s;
        }

        void EmitStatChanges(Dictionary<int, UnitStats> before)
        {
            foreach (var u in AllUnits)
            {
                if (!before.TryGetValue(u.UnitId, out var b) || u.Downed) continue;
                var n = Stats(u);
                void Buff(string kind, int amount) =>
                    Emit(new BattleEvent { Type = (int)BattleEventType.Buff, Target = u.UnitId, Amount = amount, HpAfter = u.Hp, Text = kind });
                if (n.Block > b.Block) Buff("block", n.Block - b.Block);
                if (n.Shield > b.Shield) Buff("shield", n.Shield - b.Shield);
                if (n.Attack > b.Attack) Buff("attack", n.Attack - b.Attack);
                if (n.Spell > b.Spell) Buff("spell", n.Spell - b.Spell);
                if (n.Counter > b.Counter) Buff("counter", n.Counter - b.Counter);
                if (n.Undying && !b.Undying) Buff("undying", 0);
                if (n.Covered && !b.Covered) Buff("cover", 0);
                if (n.PendingEnergy > b.PendingEnergy) Buff("energy", n.PendingEnergy - b.PendingEnergy);
                if (n.PendingEnergy < b.PendingEnergy) Buff("energy_down", b.PendingEnergy - n.PendingEnergy);
                if (n.Regen > b.Regen) Buff("regen", n.Regen - b.Regen);
            }
        }

        static bool HasDamage(IEnumerable<EffectStep> steps) =>
            steps.Any(s => s.Op.StartsWith("dmg") || s.Op == "chain_on_kill");
    }
}
