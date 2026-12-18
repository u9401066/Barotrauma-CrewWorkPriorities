// contract 2.22.7 C0 (SPEC-2.22.7 §3.4, design C2, §4.3). Owner after fan-out: K1. Advice only: CWP never calls
// CargoManager.PurchaseItems and never sells (Ref R-7.11). The store's price and stock come from Compat.StoreOffer.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 建議購買 (2.22.7 §3.4, &lt;StockFixes advisebuy&gt;): every Advise need (a row nothing aboard can close) with its missing count
    /// and, docked at a location with stores, the cheapest store's price and stock. Shown in cwp_ready, in the docked summary
    /// and once per stay as the bot line stock.advise (chatter, calm only).
    /// </summary>
    internal static class PurchaseList
    {
        /// <summary>The list is in force: &lt;StockFixes advisebuy&gt; and the ledger (off in a cwp_board legacy round).</summary>
        internal static bool On => Fixes.StockAdviseBuy.On && Fixes.StockLedger.On;

        /// <summary>The list's lines now ("潛水衣 ×1（1200 馬克，商店有 3）"), into <paramref name="into"/> (cleared first); the count. C0: none.</summary>
        internal static int Lines(List<string> into)
        {
            into?.Clear();
            return 0;
        }

        /// <summary>One stock's line ("" when it is not on the list). C0: "".</summary>
        internal static string Line(StockId id) => "";
    }
}
