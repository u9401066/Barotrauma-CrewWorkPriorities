// contract 2.22.7 C0 (SPEC-2.22.7 §3.4, V13; complete in C0). Read by K1's PurchaseList while docked at a location with stores.
// Ref R-7.10: Barotrauma v1.15.40.0 (0d8280eb13) BarotraumaShared/SharedSource/Map/Map/Location.cs (StoreInfo.Stock :259,
// StoreInfo.GetAdjustedItemBuyPrice :584, Location.Stores :782). API use only (idea-only), behind one try: a vanilla change
// to the store model costs the price column, never the purchase list.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0, V13): the location's store offers, read through one drift-prone place.</summary>
    internal static partial class Compat
    {
        /// <summary>
        /// The cheapest offer of <paramref name="prefab"/> in the stores of the campaign's current location: the adjusted buy price
        /// (daily specials and reputation as the store shows them) and the store's stock. False (0, 0) when there is no campaign
        /// or location, no store stocks it, no store prices it, or the read fails. Not a per-tick call (the docked summary).
        /// </summary>
        internal static bool StoreOffer(ItemPrefab prefab, out int price, out int available)
        {
            price = 0;
            available = 0;
            if (prefab == null) { return false; }
            try
            {
                var stores = GameMain.GameSession?.Campaign?.Map?.CurrentLocation?.Stores;
                if (stores == null) { return false; }
                foreach (var store in stores.Values)
                {
                    if (store?.Stock == null) { continue; }
                    int stock = 0;
                    foreach (var line in store.Stock)
                    {
                        if (line != null && line.ItemPrefabIdentifier == prefab.Identifier) { stock += line.Quantity; }
                    }
                    if (stock <= 0) { continue; }
                    int p = store.GetAdjustedItemBuyPrice(prefab);
                    if (p <= 0) { continue; }
                    if (price == 0 || p < price) { price = p; available = stock; }
                }
                return price > 0;
            }
            catch (Exception e)
            {
                ModLog.Error("商店報價", e);
                price = 0;
                available = 0;
                return false;
            }
        }
    }
}
