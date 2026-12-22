// 2.23.0 K2 (SPEC-2.23.0 §2; docs/design/2.23-STATION.md). Feature switches, apply at once.
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.23.0, K2): the station under attack, and the order of answers at home.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// stationdefence (2.23.0; Feature; applies now): our station under attack has a plan: the alarm stops the chores and the
        /// station trips, the fighters gather before they go in and stand guard at the people and the reactor, the sub keeps its
        /// watch, and a fight the crew can't win ends in a withdrawal to the sub with the wounded. Off: vanilla's fights and the
        /// crew's boarding alert only.
        /// </summary>
        public static readonly Switch HomeStationDefence = Add("HomeFixes", "stationdefence", true, "哨站遇襲會防守");
        /// <summary>
        /// responseorder (2.23.0; Feature; applies now): the read-only check of the order of answers at home (HomeResponse): a
        /// lower row worked by someone free and able while a higher one waits over 30 s is reported in red. Off: no check.
        /// </summary>
        public static readonly Switch HomeResponseOrder = Add("HomeFixes", "responseorder", true, "應變順序自檢");
    }
}
