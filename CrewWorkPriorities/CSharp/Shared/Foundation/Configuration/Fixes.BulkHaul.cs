// 2.23.0 K4 (SPEC-2.23.0 §4). Both switches are read at use time: off, no haul or station hand starts, and one under way puts the
// crate down and ends.
namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): &lt;StockFixes bulkhaul bulkmin&gt; and &lt;HomeFixes stationhands&gt;.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// bulkhaul (K4, §4, Feature): a pile of empties (or of what the players marked or put into the decon bin) with one exit is
        /// carried in an empty crate by one bot. Off: one piece per trip, as in 2.22.10.
        /// </summary>
        public static readonly Switch BulkHaul = Add("StockFixes", "bulkhaul", true, "大批空罐用箱子搬");
        /// <summary>bulkmin (K4, with bulkhaul): the fewest pieces with one exit that are worth a crate.</summary>
        public static readonly Number BulkMin = AddNumber("StockFixes", "bulkmin", 6f, 2f, 60f);
        /// <summary>
        /// stationhands (K4, §4, Feature): an idle resident of our own station (no workstation, no order) lends a hand with a station
        /// chore, below everything of its own. Off: residents do only what vanilla and their own mod give them.
        /// </summary>
        public static readonly Switch StationHands = Add("HomeFixes", "stationhands", true, "閒著的居民幫忙");
    }
}
