// contract 2.22.7 C0 (SPEC-2.22.7 §3.2 Storage row, A-7.10, §4.3; the spec's "StorageRoom" is this Storage part by the
// Type.Part.cs rule). Owner after fan-out: K2. The signatures are frozen: K1's ledger counts the Storage rows through RoomRows.
// Until K2 fills them: no rows, no sale pile.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K2): free cabinet room per zone as ledger rows, and the sale pile.</summary>
    internal static partial class Storage
    {
        /// <summary>
        /// 收納容量 (&lt;StockFixes storage&gt;): one row per zone, the free slots of its cabinets against
        /// Weights.StorageFreeShare of all of them (Basis.Known), into <paramref name="into"/> (cleared first); the count. C0: none.
        /// </summary>
        internal static int RoomRows(List<StockLevel> into)
        {
            into?.Clear();
            return 0;
        }

        /// <summary>The container item the crew piles things for sale into while docked (RemedyKind.SalePile, D6); null: none. C0: null.</summary>
        internal static Item SalePile => null;
    }
}
