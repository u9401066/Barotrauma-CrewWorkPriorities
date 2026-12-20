// 2.22.8 (K3, ROADMAP §2.22.8 "From 2.22.7 (review)": Announce dead letter, spec-9; I6 at sea, spec-7): two read-only
// accessors the integrator wires (ARCHITECTURE 2.22.8 stock ledger). AnnounceLetters lists the open gaps whose first remedy is Announce (or none is
// possible), keyed by their NeedKey, for a quiet dead letter (I1 and cwp_board list it; Board has no post API in K3's files).
// UncoveredAtSea lists, at sea in a calm mode, the rows the self-check's GapUncovered rule finds without work or words, for
// Outcomes' I6 monitor (which reads only StockTargets' docked rows today). <StockFixes ledger>; no switch of their own.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One open stock gap nobody can close (an Announce row): the quiet dead letter's content.</summary>
    internal readonly struct StockLetter
    {
        /// <summary>The gap's need key (the stock).</summary>
        public readonly NeedKey Key;
        /// <summary>The row's label ("電池").</summary>
        public readonly string Label;
        /// <summary>Why nobody closes it (the row's Why).</summary>
        public readonly string Why;
        /// <summary>Since when the gap is open (game seconds).</summary>
        public readonly double Since;

        /// <summary>Builds a letter.</summary>
        public StockLetter(NeedKey key, string label, string why, double since)
        {
            Key = key;
            Label = label ?? "";
            Why = why ?? "";
            Since = since;
        }
    }

    /// <summary>2.22.8 (K3): the ledger's dead-letter and I6 accessors.</summary>
    internal static partial class StockLedger
    {
        /// <summary>
        /// The open gaps whose first remedy is Announce or none (report-only rows excluded: their owner acts), into
        /// <paramref name="into"/> (cleared first). Empty while the ledger is off.
        /// </summary>
        internal static void AnnounceLetters(List<StockLetter> into)
        {
            if (into == null) { return; }
            into.Clear();
            if (!On) { return; }
            foreach (var row in order)
            {
                if (row.Missing <= 0 || row.ReportOnly || double.IsNaN(row.OpenSince)) { continue; }
                if (row.First != RemedyKind.Announce && row.First != RemedyKind.None) { continue; }
                into.Add(new StockLetter(new NeedKey(row.Id), row.Label, row.Why, row.OpenSince));
            }
        }

        /// <summary>
        /// I6 at sea: in a calm mode away from home's docked loop (not <see cref="Covered"/>), each row whose gap has neither its
        /// work nor its words (GapUncovered's rule, after its grace) as "label（why）" into <paramref name="into"/> (cleared first).
        /// </summary>
        internal static void UncoveredAtSea(List<string> into)
        {
            if (into == null) { return; }
            into.Clear();
            if (!On || Covered || !ShipMode.Gate(ShipGate.Ledger)) { return; }
            double now = Barotrauma.Timing.TotalTime;
            foreach (var row in order)
            {
                if (GapUncovered(row, now) is string why) { into.Add($"{row.Label}（{why}）"); }
            }
        }
    }
}
