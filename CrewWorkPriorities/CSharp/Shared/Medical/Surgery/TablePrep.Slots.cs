// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 K2.7, K5.1): the operating table's own slots, read once for both packages. Signature
// frozen at C0; owner after C0: K2, which reads them from the table's SubContainer/Containable with vanilla's CanBeContained
// (Neurotrauma's first slot also takes welding fuel, its third is the organ crate). K5's surgical stock rows call it: one row
// per stocked slot per table. C0 body: 2.22.10.1's fixed list (the gas, the filter).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>TablePrep's slot reader (2.22.10.2 C0 contract, K2 fills, K5 calls).</summary>
    internal static partial class TablePrep
    {
        /// <summary>
        /// The table's slots CWP stocks, into <paramref name="into"/> (cleared first): per slot the identifiers or tags that
        /// fill it, best first (the gas: analgesictank; the filter: dialyzer, toxfilter); the count. None for a non-table.
        /// </summary>
        internal static int Stocked(Item table, List<Identifier[]> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (table == null || table.Removed || !table.HasTag(TableTag)) { return 0; }
            foreach (var tags in SlotTags) { into.Add(tags); }
            return into.Count;
        }
    }
}
