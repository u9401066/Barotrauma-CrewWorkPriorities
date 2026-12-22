// 2.23.0 K5 (SPEC-2.23.0 §5): buying through vanilla's own path, the only place that calls it. Ref R250: Barotrauma v1.15.40.0
// CargoManager.PurchaseItems (each line paid by CampaignMode.TryPurchase; an unpaid line is taken off the list; what isn't
// DeliverImmediately waits in PurchasedItems and is created by CreatePurchasedItems at the next round's start, in crates in
// the main sub's cargo room). Ref R251: MultiPlayerCampaign.GetWallet(null) throws, and TryDeductFunds takes the client's own
// wallet first, then (with AllowedToManageWallets) the bank for the rest. So on a server a purchase needs a client, and that
// client's own money goes first: nothing is ever bought there without that player's word (no "auto"). Single player: the one
// bank, no client. API use only; the balance is never written here.
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 K5: vanilla's store and wallets, read and used through one place.</summary>
    internal static partial class Compat
    {
        /// <summary>The most of one item a purchase list may hold (vanilla sends the count as 0..100).</summary>
        private const int MaxPurchase = 100;

        /// <summary>
        /// The cheapest store of the current location that sells <paramref name="prefab"/> to us now, by vanilla's store menu's
        /// tests (sold here, reputation, unlock, a living merchant): its identifier, the adjusted price and how many can
        /// still be bought (stock less what is already bought). False: none, or the read fails.
        /// </summary>
        internal static bool BuyOffer(ItemPrefab prefab, out Identifier store, out int price, out int available)
        {
            store = Identifier.Empty;
            price = available = 0;
            var campaign = GameMain.GameSession?.Campaign;
            var stores = campaign?.Map?.CurrentLocation?.Stores;
            if (prefab == null || stores == null) { return false; }
            try
            {
                foreach (var pair in stores)
                {
                    var info = pair.Value;
                    if (info?.Stock == null || !prefab.CanBeBoughtFrom(info, out var offer) || !HasMerchant(pair.Key)) { continue; }
                    if (offer.RequiresUnlock && !CargoManager.HasUnlockedStoreItem(prefab)) { continue; }
                    if (!Trusted(campaign, info.Location, offer)) { continue; }
                    int stock = 0;
                    foreach (var line in info.Stock) { if (line != null && line.ItemPrefabIdentifier == prefab.Identifier) { stock += line.Quantity; } }
                    int bought = campaign.CargoManager.GetPurchasedItemCount(pair.Key, prefab);
                    int left = Math.Min(stock, MaxPurchase) - bought;
                    int p = info.GetAdjustedItemBuyPrice(prefab);
                    if (left <= 0 || p <= 0 || (price > 0 && p >= price)) { continue; }
                    (store, price, available) = (pair.Key, p, left);
                }
                return price > 0;
            }
            catch (Exception e)
            {
                ModLog.Error("採購報價", e);
                (store, price, available) = (Identifier.Empty, 0, 0);
                return false;
            }
        }

        /// <summary>The location's faction trusts us enough for this item (the store menu greys it out otherwise).</summary>
        private static bool Trusted(CampaignMode campaign, Location location, PriceInfo offer)
        {
            foreach (var need in offer.MinReputation)
            {
                bool here = location?.Faction?.Prefab.Identifier == need.Key || location?.SecondaryFaction?.Prefab.Identifier == need.Key;
                if (here && campaign.GetReputation(need.Key) < need.Value) { return false; }
            }
            return true;
        }

        /// <summary>A living merchant of this store is here (vanilla buys only through one).</summary>
        private static bool HasMerchant(Identifier store)
        {
            foreach (var c in Character.CharacterList)
            {
                if (!c.Removed && !c.IsDead && c.CampaignInteractionType == CampaignMode.InteractionType.Store && c.MerchantIdentifier == store) { return true; }
            }
            return false;
        }

        /// <summary>How many of this item are bought at this location and not delivered yet (all its stores).</summary>
        internal static int OnOrder(ItemPrefab prefab)
        {
            var campaign = GameMain.GameSession?.Campaign;
            var stores = campaign?.Map?.CurrentLocation?.Stores;
            if (prefab == null || stores == null) { return 0; }
            int n = 0;
            foreach (var id in stores.Keys) { n += campaign.CargoManager.GetPurchasedItemCount(id, prefab); }
            return n;
        }

        /// <summary>
        /// The players who may spend the crew's money, with their clients: on a server every one in the round with a character
        /// able to act that vanilla lets manage the money (ManageMoney, ManageCampaign, the owner, or its rule when nobody
        /// has it); in single player the player (client null).
        /// </summary>
        internal static List<(Character Player, Client Client)> Spenders()
        {
            var list = new List<(Character, Client)>();
            if (GameMain.GameSession?.Campaign == null) { return list; }
#if SERVER
            if (GameMain.Server == null) { return list; }
            foreach (var client in GameMain.Server.ConnectedClients)
            {
                if (client.InGame && Able(client.Character) && CampaignMode.AllowedToManageWallets(client)) { list.Add((client.Character, client)); }
            }
#else
            if (GameMain.NetworkMember == null && Able(Character.Controlled)) { list.Add((Character.Controlled, null)); }
#endif
            return list;
        }

        /// <summary>A character that can answer: there, alive and not down (vanilla's store needs that too).</summary>
        private static bool Able(Character c) => c != null && !c.Removed && !c.IsDead && !c.IsIncapacitated;

        /// <summary>What this player can pay with: the wallet and, allowed to manage it, the bank (vanilla's own sum).</summary>
        internal static int BalanceOf(Client client)
        {
            var campaign = GameMain.GameSession?.Campaign;
            return campaign == null || (client == null && GameMain.NetworkMember != null) ? 0 : campaign.GetBalance(client);
        }

        /// <summary>
        /// Buys these lines in <paramref name="store"/> for <paramref name="client"/> (null only in single player), delivered
        /// the normal way: aboard at the next round's start. The items paid for come back in <paramref name="bought"/>.
        /// </summary>
        internal static void Buy(Identifier store, IEnumerable<(ItemPrefab Prefab, int Count)> lines, Client client, List<(ItemPrefab Prefab, int Count)> bought)
        {
            var campaign = GameMain.GameSession?.Campaign;
            if (campaign == null || (client == null && GameMain.NetworkMember != null)) { return; }
            var list = new List<PurchasedItem>();
            foreach (var (prefab, count) in lines) { if (count > 0) { list.Add(new PurchasedItem(prefab, count, client) { DeliverImmediately = false }); } }
            if (list.Count == 0) { return; }
            campaign.CargoManager.PurchaseItems(store, list, removeFromCrate: false, client);
#if SERVER
            if (list.Count > 0) { campaign.CargoManager.LogNewItemPurchases(store, list, client); }
#endif
            foreach (var item in list) { bought.Add((item.ItemPrefab, item.Quantity)); }
        }
    }
}
