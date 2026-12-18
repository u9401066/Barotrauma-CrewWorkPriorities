// contract 2.22.4 C0 (SPEC-2.22.4 §3.4 Deferred, §5 K4 task 3). Owner after fan-out: K4 (the body), read by K3's Fire.Feed.
namespace CrewWorkPriorities
{
    /// <summary>The fire teams' "why nobody fights this fire" for the fire incident (read-only).</summary>
    internal static partial class FireFighting
    {
        /// <summary>
        /// Why no fire team is on hull <paramref name="hullId"/> although it burns ("封住了", "沒滅火器", "太危險" …), or null
        /// when there is no reason to give (staffed, or no known fire). C0: null.
        /// </summary>
        internal static string WhyUnstaffed(int hullId) => null;
    }
}
