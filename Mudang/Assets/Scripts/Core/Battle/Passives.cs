using System;
using System.Collections.Generic;
using System.Linq;
using Mudang.Core.Data;

namespace Mudang.Core.Battle
{
    /// <summary>캐릭터 패시브가 끼어드는 자리 (피해 전후 · 쓰러짐 · 회복 · 차례 시작).</summary>
    public sealed partial class Battle
    {
        /// <summary>방어도로 막기 전에 피해를 바꾸는 패시브.</summary>
        int BeforeHit(Unit source, Unit target, int raw) => raw;

        /// <summary>한 번 맞은 뒤.</summary>
        void OnHit(Unit source, Unit target, DamageResult r) { }

        /// <summary>반격 효과로 되받아친 뒤.</summary>
        void AfterReflect(Unit reflector, DamageResult r) { }

        /// <summary>누가 쓰러졌을 때.</summary>
        void OnUnitDowned(Unit u) { }

        /// <summary>회복을 받았을 때.</summary>
        void OnHealed(Unit u, int amount) { }

        /// <summary>차례 시작 (독 · 재생 뒤).</summary>
        void OnTurnStart(Unit u) { }
    }
}
