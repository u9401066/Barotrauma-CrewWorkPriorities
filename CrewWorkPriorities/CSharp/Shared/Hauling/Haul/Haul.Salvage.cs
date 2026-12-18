// contract 2.22.7 C0 (SPEC-2.22.7 §3.9 "Jobs", S2, §4.3). Owner after fan-out: K3. The signature is frozen: K3's salvage jobs
// call it for a wet or outside route, a heavy suit or more than one big item. Until K3 fills it: null, and the caller keeps the
// dry StockMove executor.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K3): the salvage haul, an explicit list carried across water.</summary>
    internal static partial class Haul
    {
        /// <summary>
        /// The salvage haul (§3.9 S2): an AIObjectiveHaul with exactly <paramref name="items"/> (no same-kind expansion) that suits
        /// up, carries across water and stows at <paramref name="home"/> once inside and dry; null when it can't (the caller keeps
        /// AIObjectiveStockMove). C0: null.
        /// </summary>
        internal static AIObjective ForSalvage(Character bot, IReadOnlyList<Item> items, ItemContainer home) => null;
    }
}
