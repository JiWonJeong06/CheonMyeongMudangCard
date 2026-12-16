using System;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>
    /// 궁극기 게이지 (14_새_시스템_검토 · 16번 요약 4, 2026-12-16 정지원).
    /// 카드 한 장마다 비용 + 2, 직업군 몫 +5 (수호 = 적에게 맞음 · 공격 = 적을 때림 · 지원 = 회복함), 콤보 성공 +2.
    /// 차면 궁극기 카드(비용 0 · 소멸)가 손패에 들어온다. 전투가 끝나면 0 (전투마다 새로 시작).
    /// </summary>
    public sealed partial class Battle
    {
        public const int GaugePerCard = 2, GaugeRoleBonus = 5, GaugeCombo = 2;

        // 카드 하나를 처리하는 동안: 적을 때렸는지 · 회복했는지 (게이지 몫)
        bool resolvingCard, cardHit, cardHealed;

        void SetSkills(AllyUnit a, int passiveLevel, int ultLevel)
        {
            a.PassiveLevel = Math.Max(0, Math.Min(2, passiveLevel));
            a.UltLevel = Math.Max(0, Math.Min(2, ultLevel));
            a.Passive = db.GetSkill(a.Def.Id, SkillKind.Passive, a.PassiveLevel);
            a.Ult = db.GetSkill(a.Def.Id, SkillKind.Ultimate, a.UltLevel);
        }

        public void AddGauge(AllyUnit a, int amount)
        {
            if (a.Ult == null || amount <= 0 || a.Downed) return;
            int before = a.Gauge;
            a.Gauge = Math.Min(a.GaugeMax, a.Gauge + amount);
            if (a.Gauge > before) Log.Add(L.F("  {0}: 궁극기 게이지 {1}/{2}", a.Name, a.Gauge, a.GaugeMax));
            if (CurrentActor == a) OfferUltimate(a);
        }

        /// <summary>게이지가 찼고 내 차례면 궁극기 카드를 손패에 넣는다 (이미 있으면 그대로).</summary>
        void OfferUltimate(AllyUnit a)
        {
            if (!a.GaugeFull || a.Downed || a.Hand.Any(c => c.Def.IsUltimate)) return;
            a.Hand.Add(new CardInstance(nextCardId++, a.Ult.Card));
            Log.Add(L.F("  {0}: 궁극기 「{1}」 준비됨", a.Name, a.Ult.Name));
        }

        /// <summary>피해 하나가 들어갈 때: 게이지 몫 기록.</summary>
        void NoteHitForGauge(Unit source, Unit target)
        {
            if (resolvingCard && source == CurrentActor && source.IsAlly && !target.IsAlly) cardHit = true;
            if (!source.IsAlly && target is AllyUnit hit) enemyActionHits.Add(hit);
        }

        readonly System.Collections.Generic.HashSet<AllyUnit> enemyActionHits = new System.Collections.Generic.HashSet<AllyUnit>();

        /// <summary>적 행동 하나가 끝나면: 맞은 수호 아군 +5 (행동 하나에 한 번).</summary>
        void GaugeAfterEnemyAction()
        {
            foreach (var a in enemyActionHits)
                if (a.Alive && a.RoleNow == ClassRole.Guardian) AddGauge(a, GaugeRoleBonus);
            enemyActionHits.Clear();
        }
    }
}
