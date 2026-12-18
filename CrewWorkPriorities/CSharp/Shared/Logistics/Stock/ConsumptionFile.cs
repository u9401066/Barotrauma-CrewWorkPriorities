// contract 2.22.7 C0 (SPEC-2.22.7 §3.5, design C3/D8, §4.3). Owner after fan-out: K1. Host only (a client never reads or
// writes), never in the save: ModConfigs/CrewWorkPriorities/campaigns/<save>_<seed hash>/consumption.xml. File IO only at
// the round start and end (App calls Load and Save there), never in a tick; an error is one [CWP 庫存] Problem line.
namespace CrewWorkPriorities
{
    /// <summary>
    /// 消耗紀錄 (2.22.7 §3.5, &lt;StockFixes persist&gt;): units used per hour at sea per stock, smoothed per trip (APPROX A-7.1),
    /// read at the round start and written at its end; missing or unreadable means the default rates.
    /// </summary>
    internal static class ConsumptionFile
    {
        /// <summary>The file is read and written: &lt;StockFixes persist&gt; (off in a cwp_board legacy round, D-7.12).</summary>
        internal static bool On => Fixes.StockPersist.On;

        /// <summary>Round start (App): reads the campaign's rates. C0: nothing (default rates).</summary>
        internal static void Load() { }

        /// <summary>Round end (App, after the round report): writes the rates. C0: nothing.</summary>
        internal static void Save() { }

        /// <summary>A stock's rate in units per hour at sea (NaN: no history: the row's default rate, StockRules.DefaultRate). C0: NaN.</summary>
        internal static float Rate(StockId id) => float.NaN;

        /// <summary>The mean length of the last trips in hours (NaN: none: &lt;StockFixes triphours&gt;). C0: NaN.</summary>
        internal static float TripHours() => float.NaN;
    }
}
