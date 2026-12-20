// 2.22.7 K1 (SPEC-2.22.7 §3.4, design C2, §4.3; contract C0). Advice only: CWP never calls CargoManager.PurchaseItems and never
// sells (Ref R85). The store's price and stock come from Compat.StoreOffer (Location.Stores, StoreInfo.Stock,
// GetAdjustedItemBuyPrice; Location.cs @ 0d8280eb13). Docked at a location with stores that is not our own station, the list
// is said once per stay: one "[CWP 採購]" key line and the bot line stock.advise / stock.advise.noprice (chatter, calm only:
// D7; the first crew bot with a radio, Speech.Anyone).
using Barotrauma;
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

        /// <summary>The list is said this long after docking (s): the ledger has counted in port by then.</summary>
        private const double SayAfter = 30.0;
        /// <summary>At most this many items in the bot's line.</summary>
        private const int SpokenItems = 3;
        /// <summary>Game seconds the current stay began (NaN: not docked at a store).</summary>
        private static double staySince = double.NaN;
        /// <summary>The list was said this stay.</summary>
        private static bool said;
        /// <summary>Scratch: the list's lines.</summary>
        private static readonly List<string> scratch = new List<string>();

        /// <summary>Docked at an outpost with stores that is not our own station (the prices are read there).</summary>
        internal static bool AtStore
        {
            get
            {
                if (!WorldState.Docked || !WorldState.AtOutpost || HomeScope.Station != null) { return false; }
                var stores = GameMain.GameSession?.Campaign?.Map?.CurrentLocation?.Stores;
                return stores != null && stores.Count > 0;
            }
        }

        /// <summary>The list's lines now ("潛水衣 ×1（1200 馬克，商店有 3）"), into <paramref name="into"/> (cleared first); the count.</summary>
        internal static int Lines(List<string> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (!On) { return 0; }
            foreach (var row in StockLedger.All)
            {
                string line = Line(row.Id);
                if (line.Length > 0) { into.Add(line); }
            }
            return into.Count;
        }

        /// <summary>One stock's line ("" when it is not on the list: met, or something aboard can close it).</summary>
        internal static string Line(StockId id)
        {
            if (!On) { return ""; }
            var row = StockLedger.Of(id);
            if (!Listed(row)) { return ""; }
            string text = $"{row.Label} ×{row.Missing}";
            var prefab = PrefabOf(row);
            if (!AtStore || prefab == null) { return text; }
            return Compat.StoreOffer(prefab, out int price, out int available) ? $"{text}（{price} 馬克，商店有 {available}）" : $"{text}（價格讀不到）";
        }

        /// <summary>
        /// The row is on the list: missing units, nothing aboard can close them (Advise first), and something a store sells
        /// (2.22.7 review ledger-2: never free cabinet room, the battery's charge, blood or a turret's loose rounds).
        /// </summary>
        private static bool Listed(StockLedger.Row row) =>
            row != null && row.Missing > 0 && row.First == RemedyKind.Advise &&
            row.Id.Kind is not (StockKind.Storage or StockKind.Battery or StockKind.Blood or StockKind.TurretAmmo);

        /// <summary>A row's name in the players' language: the item's own name when one is known, else the ledger's label.</summary>
        private static string NameOf(StockLedger.Row row) => PrefabOf(row)?.Name.Value is string name && name.Length > 0 ? name : row.Label;

        /// <summary>What would be bought for a row: the target's crafted item (its MakeId), a medicine's own item; null: none known.</summary>
        private static ItemPrefab PrefabOf(StockLedger.Row row)
        {
            string id = row.Count != null ? row.Count.Target.MakeId : row.Id.Kind == StockKind.Medicine ? row.Id.Variant : null;
            return !string.IsNullOrEmpty(id) && ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var prefab) ? prefab : null;
        }

        /// <summary>
        /// At each ledger count: once per stay at a store, after <see cref="SayAfter"/> seconds, in a calm mode, the list as one
        /// "[CWP 採購]" key line and the bot line stock.advise (with the total price) or stock.advise.noprice (chatter).
        /// </summary>
        internal static void Step(double now)
        {
            if (!AtStore)
            {
                staySince = double.NaN;
                said = false;
                return;
            }
            if (double.IsNaN(staySince)) { staySince = now; }
            if (said || !On || !ShipMode.Gate(ShipGate.Ledger) || now - staySince < SayAfter) { return; }
            if (Lines(scratch) == 0) { return; }
            said = true;
            Log.Key(LogArea.Logistics, $"[CWP 採購] 建議購買：{string.Join("、", scratch)}");
            Say();
            scratch.Clear();
        }

        /// <summary>The stay's bot line: up to 3 items "[item] ×[n]" and the total price of those with one.</summary>
        private static void Say()
        {
            string items = "";
            int total = 0, shown = 0;
            foreach (var row in StockLedger.All)
            {
                if (shown >= SpokenItems || !Listed(row)) { continue; }
                // 2.22.7 review (experience-3): the item's own name, joined the language's way (list.join).
                string piece = $"{NameOf(row)} ×{row.Missing}";
                items = shown == 0 ? piece : global::CrewWorkPriorities.Lines.Get("list.join", "[a]、[b]", ("a", items), ("b", piece));
                shown++;
                var prefab = PrefabOf(row);
                if (prefab != null && Compat.StoreOffer(prefab, out int price, out _)) { total += price * row.Missing; }
            }
            if (shown == 0) { return; }
            var speaker = Speech.Anyone();
            if (speaker == null) { return; }
            // Said only at a store (Step): no price read is "look here", never "at the next port" (experience-1).
            string text = total > 0
                ? global::CrewWorkPriorities.Lines.Get("stock.advise", "船上缺[items]，這裡買得到（約 [price] 馬克），要買嗎？", ("items", items), ("price", total.ToString()))
                : global::CrewWorkPriorities.Lines.Get("stock.advise.noprice", "船上缺[items]，價格讀不到，看看這裡的商店有沒有。", ("items", items));
            Speech.Say(speaker, Talk.Chatter, Topic.Readiness, text, "cwpstockadvise", 600f, crew: true);
        }

        /// <summary>Round start: a new stay.</summary>
        internal static void Reset()
        {
            staySince = double.NaN;
            said = false;
            scratch.Clear();
        }
    }
}
