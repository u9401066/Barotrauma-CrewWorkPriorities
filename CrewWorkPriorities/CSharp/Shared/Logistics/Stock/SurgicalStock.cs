// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §2 K5.1, K5.3): the surgical consumables' rows in the stock ledger. Signature frozen at
// C0; owner after C0: K5, which builds the rows under <StockFixes surgical> (sutures, the tables' gas and filter through
// TablePrep.Stocked, drainage, needles, implants) and feeds the crisis crafting under <CareFixes surgerycraft>. K2's table prep
// asks Covers before it says "nothing aboard" for a slot (K5's row then names the remedy). C0 body: no rows.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The surgical stock rows (2.22.10.2 C0 contract, K5 fills).</summary>
    internal static class SurgicalStock
    {
        /// <summary>
        /// A surgical stock row covers this table slot or item (any of <paramref name="fits"/>): its shortage is the ledger's
        /// (moved, drawn, crafted or advised there), so the table prep only notes it. C0: never.
        /// </summary>
        internal static bool Covers(IReadOnlyList<Identifier> fits) => false;
    }
}
