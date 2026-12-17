// 2.22.0 P1 matrix: the 14 adapters in this folder, in the design's order. Connected by the base: Wiring hands Create() to
// DomainHost.Use at start-up.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The ship's domains, in the order <see cref="DomainHost"/> runs them and cwp_matrix lists them (2.22 design §2: 維生,
    /// 損管, 電力, 航行, 戰鬥, 醫療, 後勤, 保養, 經濟, 母港, 船外, 任務與事件, 船員管理, 通訊與回報). The 2.22.0 adapters only wrap
    /// the existing code; they live here, in App, because several domains span areas or name no area of their own.
    /// </summary>
    internal static class DomainList
    {
        /// <summary>Every domain, once, at start-up (every concrete <see cref="ShipDomain"/> is made here: P2's CWP200).</summary>
        public static IReadOnlyList<ShipDomain> Create() => new ShipDomain[]
        {
            new LifeSupportDomain(),
            new DamageDomain(),
            new PowerDomain(),
            new NavigationDomain(),
            new CombatDomain(),
            new MedicalDomain(),
            new LogisticsDomain(),
            new UpkeepDomain(),
            new EconomyDomain(),
            new HomeDomain(),
            new OutsideDomain(),
            new MissionDomain(),
            new CrewDomain(),
            new CommsDomain(),
        };
    }
}
