// contract 2.22.7 C0 (SPEC-2.22.7 §3.5, design C3/D8, §4.3). Owner after fan-out: K1. Host only, never in the save:
// trips.jsonl beside consumption.xml, one line per round at sea, pruned to <StockFixes keeptrips> lines (+20 slack).
namespace CrewWorkPriorities
{
    /// <summary>
    /// 航程帳 (2.22.7 §3.5, &lt;StockFixes persist&gt;): one JSON line per round at sea (times, places, hours, units used per
    /// stock, incidents by kind, salvage by role, advice count), written at the round end.
    /// </summary>
    internal static class TripLedger
    {
        /// <summary>Round end (App, after the round report and before ConsumptionFile.Save): appends the round's line. C0: nothing.</summary>
        internal static void Close() { }
    }
}
