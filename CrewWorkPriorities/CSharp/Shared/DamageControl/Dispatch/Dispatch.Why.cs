// contract 2.22.4 C0 (SPEC-2.22.4 §3.4 Deferred, §5 K4 task 3). Owner after fan-out: K4 (the body), read by K3's Breach.Feed.
namespace CrewWorkPriorities
{
    /// <summary>Damage control's "why nobody works this hull" for the breach incident (read-only).</summary>
    internal static partial class Dispatch
    {
        /// <summary>
        /// Why no repair or weld team is on hull <paramref name="hullId"/> although it has known damage ("等抽水", "封住了",
        /// "沒人手" …), or null when there is no reason to give (staffed, or nothing known). C0: null.
        /// </summary>
        internal static string WhyUnstaffed(int hullId) => null;
    }
}
