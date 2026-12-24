// 2.23.0 K4 (SPEC-2.23.0 §4). Both switches are read at use time: off, no haul or station hand starts, and one under way puts the
// crate down and ends.
namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): &lt;StockFixes bulkhaul bulkmin&gt; and &lt;HomeFixes stationhands&gt;; 2.26.2: &lt;HomeFixes stationscrap&gt;.</summary>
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
        /// stationhands (K4, §4, Feature): a resident of our own station with nothing of his own to do takes the station's jobs before
        /// the crew (2.26.2: also one with a workstation, and tanks, fuel and tidying too), below everything of his own. Off:
        /// residents do only what vanilla and their own mod give them.
        /// </summary>
        public static readonly Switch StationHands = Add("HomeFixes", "stationhands", true, "閒著的居民幫忙");
        /// <summary>
        /// stationscrap (2.26.2, Feature): our own station's used-up things go to the deconstructor: what can't be filled again, and
        /// the empties of a kind far above need (BulkRules.ToScrap). Off: the station's things are never taken apart, as before.
        /// </summary>
        public static readonly Switch StationScrap = Add("HomeFixes", "stationscrap", true, "哨站用完的東西拿去拆");
    }
}
