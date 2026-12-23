// 2.22.7 K1 (SPEC-2.22.7 §3.4, design C2, §4.3; contract C0). Advice only: this list never buys and never
// sells (Ref R85). 2.23.0 K5: with <Purchase mode="ask"> the stay's bot line is a question instead, and Logistics/Purchase buys
// the list on a player's "!買" (Ref R250). The store's price and stock come from Compat.StoreOffer (Location.Stores, StoreInfo.Stock,
// GetAdjustedItemBuyPrice; Location.cs @ 0d8280eb13). Docked at a location with stores that is not our own station, the list
// is said once per stay: one "[CWP 採購]" key line and the bot line stock.advise / stock.advise.noprice (chatter, calm only:
// D7; the first crew bot with a radio, Speech.Anyone).
// 2.22.10.2 K5 (SPEC-2.22.10.2 §2 K5.2): docked at our own station the list is said once per docking too, as what to buy at
// the next port (stock.advise.home, no price), or with the prices when the home location has stores of its own (Location.Stores
// is null or empty where it has none: Ref R169, Location.cs UpdateStoreIdentifiers @ 0d8280eb13; then as at a store). The readiness
// list's 「家裡補不到」 keeps naming the stuck targets; this says what of it is bought.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 建議購買 (2.22.7 §3.4, &lt;StockFixes advisebuy&gt;): every Advise need (a row nothing aboard can close) with its missing count
    /// and, docked at a location with stores, the cheapest store's price and stock. Shown in cwp_ready, in the docked summary
    /// and once per stay as the bot line stock.advise (chatter, calm only).
    /// </summary>
    internal static partial class PurchaseList
    {
        /// <summary>The list is in force: &lt;StockFixes advisebuy&gt; and the ledger (off in a cwp_board legacy round).</summary>
        internal static bool On => Fixes.StockAdviseBuy.On && Fixes.StockLedger.On;

        /// <summary>The list is said this long after docking (s): the ledger has counted in port by then.</summary>
        private const double SayAfter = 30.0;
        /// <summary>At most this many items in the bot's line.</summary>
        private const int SpokenItems = 3;
        /// <summary>Game seconds the current stay began (NaN: not docked at a store).</summary>
        private static ref double staySince => ref Mine.staySince;
        /// <summary>The list was said this stay.</summary>
        private static ref bool said => ref Mine.said;
        /// <summary>Scratch: the list's lines.</summary>
        private static List<string> scratch => Mine.scratch;

        /// <summary>Docked at an outpost with stores that is not our own station (the prices are read there).</summary>
        internal static bool AtStore => WorldState.Docked && WorldState.AtOutpost && HomeScope.Station == null && HereStores;

        /// <summary>
        /// 2.22.10.2 K5: docked at our own station with it joined (the home stay's list: what to buy at the next port), with
        /// &lt;StockFixes homelist&gt; on (review correctness-7; off: 2.22.10.1, nothing said at home and no prices there).
        /// </summary>
        internal static bool AtHome => Fixes.StockHomeList.On && WorldState.Docked && HomeScope.Station != null && HomeScope.Joined;

        /// <summary>The current location has stores of its own (Location.Stores: null or empty where it has none).</summary>
        private static bool HereStores
        {
            get
            {
                var stores = GameMain.GameSession?.Campaign?.Map?.CurrentLocation?.Stores;
                return stores != null && stores.Count > 0;
            }
        }

        /// <summary>Prices can be read here: at a store, or (2.22.10.2 K5) at home when its location has stores.</summary>
        private static bool Priced => AtStore || (AtHome && HereStores);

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
            if (!Priced || prefab == null) { return text; }
            return Compat.StoreOffer(prefab, out int price, out int available) ? $"{text}（{price} 馬克，商店有 {available}）" : $"{text}（價格讀不到）";
        }

        /// <summary>
        /// The row is on the list: missing units, nothing aboard can close them (Advise first), and something a store sells
        /// (2.22.7 review ledger-2: never free cabinet room, the battery's charge, blood or a turret's loose rounds).
        /// </summary>
        internal static bool Listed(StockLedger.Row row) =>
            row != null && row.Missing > 0 && row.First == RemedyKind.Advise &&
            row.Id.Kind is not (StockKind.Storage or StockKind.Battery or StockKind.Blood or StockKind.TurretAmmo);

        /// <summary>A row's name in the players' language: the item's own name when one is known, else the ledger's label.</summary>
        private static string NameOf(StockLedger.Row row) => PrefabOf(row)?.Name.Value is string name && name.Length > 0 ? name : row.Label;

        /// <summary>What would be bought for a row: the target's crafted item (its MakeId), a medicine's own item; null: none known.</summary>
        internal static ItemPrefab PrefabOf(StockLedger.Row row)
        {
            string id = row.Count != null ? row.Count.Target.MakeId : row.Id.Kind is StockKind.Medicine or StockKind.Material ? row.Id.Variant : null;
            return !string.IsNullOrEmpty(id) && ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var prefab) ? prefab : null;
        }

        /// <summary>
        /// At each ledger count: once per stay at a store, after <see cref="SayAfter"/> seconds, in a calm mode, the list as one
        /// "[CWP 採購]" key line and the bot line stock.advise (with the total price) or stock.advise.noprice (chatter).
        /// 2.22.10.2 K5: once per docking at home too: with no stores there as what to buy at the next port (stock.advise.home).
        /// </summary>
        internal static void Step(double now)
        {
            bool store = AtStore;
            bool home = !store && AtHome;
            if (!store && !home)
            {
                staySince = double.NaN;
                said = false;
                Purchase.NewStay();
                return;
            }
            Purchase.Step(now);
            if (double.IsNaN(staySince)) { staySince = now; }
            if (said || !On || !ShipMode.Gate(ShipGate.Ledger) || now - staySince < SayAfter) { return; }
            if (Lines(scratch) == 0) { return; }
            said = true;
            bool nextPort = home && !HereStores;
            Log.Key(LogArea.Logistics, nextPort ? $"[CWP 採購] 家裡補不到，下一個港口要買：{string.Join("、", scratch)}" : $"[CWP 採購] 建議購買：{string.Join("、", scratch)}");
            // 2.23.0 K5 (<Purchase mode="ask">): the question takes the advice's place, one line per docking.
            if (nextPort || !Purchase.Ask(now)) { Say(nextPort); }
            scratch.Clear();
        }

        /// <summary>
        /// The stay's bot line: up to 3 items "[item] ×[n]" and the total price of those with one; <paramref name="nextPort"/>
        /// (2.22.10.2 K5, at home with no stores): what to buy at the next port, no price.
        /// </summary>
        private static void Say(bool nextPort)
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
            // Said only at a store (Step): no price read is "look here", never "at the next port" (experience-1). 2.22.10.2 K5:
            // at home without stores it is "at the next port", and only there.
            string text = nextPort
                ? global::CrewWorkPriorities.Lines.Get("stock.advise.home", "家裡補不到[items]，下一個港口記得買。", ("items", items))
                : total > 0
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
