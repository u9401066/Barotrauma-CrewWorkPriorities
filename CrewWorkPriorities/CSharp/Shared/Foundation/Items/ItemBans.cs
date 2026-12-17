using Barotrauma;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 禁用清單 (2.20.5): items that don't work with the medical mod in use and that the user wants out of the game, from
    /// medical.xml's &lt;Ban item why store loot&gt; rows in the packs whose mod is enabled (the original mods may never fix
    /// them). An item prefab can't be taken out of the game safely (saves hold it, clients and other mods refer to it), so
    /// a ban keeps it from being used and from appearing anew, and leaves alone what exists: no bot uses, fetches,
    /// carries, restocks, makes or asks for one, and none counts as aboard (every count asks here); the stores and the
    /// round start's placement in containers are the Bans feature's patches. A row whose item has no prefab (a mod this
    /// player doesn't have) is ignored, so the public list can name any mod's items. It sits below the features because
    /// the profiles' gear entries ask it too. Resolved once per round (<see cref="Reset"/>), on the first question.
    /// </summary>
    internal static class ItemBans
    {
        /// <summary>Who asks: the bots (anything they do with an item), the stores, the round start's placement in containers.</summary>
        internal enum Caller { Bots, Store, Loot }

        /// <summary>One &lt;Ban&gt; row for one item.</summary>
        internal sealed class Row
        {
            public Identifier Item;
            public string Why = "", Mod = "";
            /// <summary>Stores stop offering it; the round start stops putting it in containers.</summary>
            public bool Store = true, Loot = true;
        }

        /// <summary>&lt;Bans&gt; in priorities.xml (registered by the Bans feature): the switches.</summary>
        internal static class Settings
        {
            /// <summary>The ban list applies (off: banned items are ordinary items again).</summary>
            public static bool Enabled = true;
            /// <summary>Stores stop offering banned items (rows with store="false" excepted).</summary>
            public static bool Stores = true;
            /// <summary>The round start stops putting banned items in containers (rows with loot="false" excepted).</summary>
            public static bool Loot = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Stores = r.Bool("stores", true);
                Loot = r.Bool("loot", true);
            }
        }

        /// <summary>The rows whose item exists, by item (null: not resolved since the last reset).</summary>
        private static Dictionary<Identifier, Row> active;
        /// <summary>The rows whose item has no prefab here: shown by cwp_medical, applied to nothing.</summary>
        private static List<Row> absent = new List<Row>();

        /// <summary>Round start: read the rows again on the first question (the packs enabled may have changed).</summary>
        public static void Reset() => active = null;

        /// <summary>The rows in force, read on the first question after a reset (store creation runs between rounds too).</summary>
        private static Dictionary<Identifier, Row> Table
        {
            get
            {
                if (active == null) { Load(); }
                return active;
            }
        }

        /// <summary>The rows in force (their items exist).</summary>
        internal static IReadOnlyCollection<Row> Active => Table.Values;

        /// <summary>The rows whose item isn't in this game (a mod this player lacks, or a typo): listed, never applied.</summary>
        internal static IReadOnlyList<Row> Absent
        {
            get
            {
                _ = Table;
                return absent;
            }
        }

        /// <summary>The list applies at all: its switch, and CWP's own.</summary>
        private static bool On => Settings.Enabled && Config.Enabled;

        /// <summary>Banned for the bots: never used, fetched, carried, restocked, made, asked for or counted aboard.</summary>
        internal static bool Banned(Identifier item) => On && Table.Count > 0 && Table.ContainsKey(item);

        /// <summary><see cref="Banned(Identifier)"/> for a prefab (null: no).</summary>
        internal static bool Banned(ItemPrefab prefab) => prefab != null && Banned(prefab.Identifier);

        /// <summary>This caller leaves it out (the store's shelves, the round start's containers, the bots).</summary>
        internal static bool From(ItemPrefab prefab, Caller caller) =>
            prefab != null && On && Table.Count > 0 && Table.TryGetValue(prefab.Identifier, out var row) && Forbids(row, caller, true, Settings.Stores, Settings.Loot);

        /// <summary>Why it is banned ("" when the row says nothing), or null when it isn't.</summary>
        internal static string Why(Identifier item) => Banned(item) ? Table[item].Why : null;

        /// <summary>A bot's list of treatments loses the banned items (from first aid's look at what to give).</summary>
        internal static void Drop(Dictionary<Identifier, float> suitability)
        {
            if (!On || suitability.Count == 0 || Table.Count == 0) { return; }
            Drop(suitability, Banned);
        }

        /// <summary>Reads the &lt;Ban&gt; rows of the enabled packs in medical.xml and keeps those whose item exists.</summary>
        private static void Load()
        {
            var rows = new List<Row>();
            try
            {
                string path = Path.Combine(Config.ModDir ?? "", "medical.xml");
                if (File.Exists(path))
                {
                    // 2.22.2 C0: the mods' packs are included from Integrations/<Mod>/medical.xml in their old order.
                    foreach (var pack in IntegrationData.MedicalPacks(XDocument.Load(path).Root, null))
                    {
                        string mods = (string)pack.Attribute("mod") ?? "";
                        if (!Config.AnyEnabled(mods)) { continue; }
                        foreach (var e in pack.Elements("Ban")) { rows.AddRange(Parse(e, mods, null)); }
                    }
                }
            }
            catch (Exception e) { ModLog.Error("ItemBans.Load", e); }
            (active, absent) = Resolve(rows, id => ItemPrefab.Prefabs.ContainsKey(id));
        }

        /// <summary>
        /// One &lt;Ban item="a,b" why store loot /&gt; element as one row per item (pure): store and loot default to true,
        /// anything but true or false is reported and taken as true; no item is reported and gives no row (wrong ids are
        /// not: a mod this player lacks). Checked by cwp:selftest.
        /// </summary>
        internal static List<Row> Parse(XElement e, string mod, List<string> warnings)
        {
            var rows = new List<Row>();
            var items = ((string)e.Attribute("item") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (items.Length == 0)
            {
                warnings?.Add($"medical.xml：<Ban> 要有 item（{e}）");
                return rows;
            }
            bool store = Flag(e, "store", warnings), loot = Flag(e, "loot", warnings);
            string why = (string)e.Attribute("why") ?? "";
            foreach (var id in items) { rows.Add(new Row { Item = id.ToIdentifier(), Why = why, Mod = mod ?? "", Store = store, Loot = loot }); }
            return rows;
        }

        /// <summary>A true/false attribute of a row: missing is true, anything else is reported and taken as true.</summary>
        private static bool Flag(XElement e, string name, List<string> warnings)
        {
            string value = ((string)e.Attribute(name))?.Trim();
            if (string.IsNullOrEmpty(value) || value.Equals("true", StringComparison.OrdinalIgnoreCase)) { return true; }
            if (value.Equals("false", StringComparison.OrdinalIgnoreCase)) { return false; }
            warnings?.Add($"medical.xml：<Ban> {name}=\"{value}\" 看不懂（true 或 false），當成 true（{(string)e.Attribute("item")}）");
            return true;
        }

        /// <summary>
        /// The rows that apply (pure): only items that exist; an item in several rows is banned as widely as any of them
        /// says (store or loot from any row), with the first reason given. Checked by cwp:selftest.
        /// </summary>
        internal static (Dictionary<Identifier, Row> Active, List<Row> Absent) Resolve(IEnumerable<Row> rows, Func<Identifier, bool> exists)
        {
            var found = new Dictionary<Identifier, Row>();
            var missing = new List<Row>();
            foreach (var row in rows)
            {
                if (!exists(row.Item))
                {
                    missing.Add(row);
                    continue;
                }
                if (!found.TryGetValue(row.Item, out var had))
                {
                    found[row.Item] = new Row { Item = row.Item, Why = row.Why, Mod = row.Mod, Store = row.Store, Loot = row.Loot };
                    continue;
                }
                had.Store |= row.Store;
                had.Loot |= row.Loot;
                if (had.Why.Length == 0) { had.Why = row.Why; }
            }
            return (found, missing);
        }

        /// <summary>
        /// What a row forbids for this caller (pure): the bots always; the stores and the containers only where the row
        /// and the switch both say so. Nothing with the list switched off. Checked by cwp:selftest.
        /// </summary>
        internal static bool Forbids(Row row, Caller caller, bool enabled, bool stores, bool loot) =>
            enabled && row != null && caller switch
            {
                Caller.Store => stores && row.Store,
                Caller.Loot => loot && row.Loot,
                _ => true,
            };

        /// <summary>Removes the banned items from a list of treatments (pure); how many went. Checked by cwp:selftest.</summary>
        internal static int Drop(Dictionary<Identifier, float> suitability, Func<Identifier, bool> banned)
        {
            List<Identifier> gone = null;
            foreach (var id in suitability.Keys)
            {
                if (banned(id)) { (gone ??= new List<Identifier>()).Add(id); }
            }
            if (gone == null) { return 0; }
            foreach (var id in gone) { suitability.Remove(id); }
            return gone.Count;
        }

        /// <summary>
        /// For the medic's salvage (pure): a banned item may be deconstructed for an ingredient although medical.xml lists
        /// no &lt;Salvage&gt; row for it. Checked by cwp:selftest.
        /// </summary>
        internal static bool Expendable(bool listed, bool banned) => listed || banned;

        /// <summary>
        /// For the medic's salvage (pure): the rule "medicine is never deconstructed" holds for medicine that isn't banned;
        /// every other rule (gear, mission goods, precious, carried, in use, just handled, too dear) stays. Checked by cwp:selftest.
        /// </summary>
        internal static bool KeptAsMedicine(bool medicine, bool banned) => medicine && !banned;
    }
}
