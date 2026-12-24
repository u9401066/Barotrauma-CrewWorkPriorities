// 2.22.1 P3: counting the stocks per side (SPEC §6.1), at most every 5 s, from the item scan (only the items whose prefab can
// be the kind) and Refuel's station lines; each target's state change is one "[CWP 庫存]" line.
// 2.22.7 K1 (SPEC-2.22.7 §3.1 "Docked view", W6, <StockFixes ledger>): the count itself is CountRows, which the stock ledger
// runs at sea and in port (StockLedger.Count); docked at home this module takes the ledger's rows (one count) and plans and
// says as in 2.22.6. With the ledger off, or its rows stale, it counts itself (2.22.6). ItemIndex's candidates became
// ItemScan.Candidates (the same superset, without ItemIndex's copy of the world). 2.22.10 K3 (§3.5): the count itself is in
// StockTargets.Recount.cs (loops, pooled rows).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What each target has, wants, and can be closed with, as of the last count.</summary>
    internal static partial class StockTargets
    {
        /// <summary>Where a counted item is, for its target.</summary>
        internal enum Spot
        {
            /// <summary>Not counted (away, not ours, the station's thing on the sub's side or the reverse, loaded in a reactor).</summary>
            None = 0,
            /// <summary>On the sub side in a container or on our crew: counted as have.</summary>
            SubStocked,
            /// <summary>On the sub side but out of any home: lying loose, or sitting in a fabricator or deconstructor.</summary>
            SubLoose,
            /// <summary>The station's own, stored in one of its cabinets or crates: a spare the sub may draw above the reserve.</summary>
            StationStocked,
        }

        /// <summary>One target as of the last count.</summary>
        internal sealed class Row
        {
            /// <summary>The target.</summary>
            public StockTarget Target;
            /// <summary>The gap handed out by Gaps.</summary>
            public StockGap Gap;
            /// <summary>The sub's spares out of their home (moved first).</summary>
            public readonly List<Item> Loose = new List<Item>();
            /// <summary>The station's spares the sub may draw (fullest first), at most <see cref="StockGap.Drawable"/> of them are taken.</summary>
            public readonly List<Item> Spares = new List<Item>();
            /// <summary>2.22.7 recheck 5 (r5a-2): what the station keeps of <see cref="Spares"/> for the sub's draws (StationReserve; sub rows).</summary>
            public int Reserve;
            /// <summary>Being made at a fabricator now (counted against the craft).</summary>
            public int Making;
            /// <summary>The craft plan (null: not crafted, or no plan was made).</summary>
            public CraftPlanner.Plan Plan;
            /// <summary>Why nothing can be started for an open gap now (null: something is under way or can start).</summary>
            public string Why;
            /// <summary>The reason is a wait (a fabricator in use, a player at it): not a fault for monitor I6.</summary>
            public bool Wait;
            /// <summary>2.22.7 (K1): spent units on our subs to refill or recycle (<see cref="Spent"/>), and one of them.</summary>
            public int Empty;
            /// <summary>2.22.7 (K1): one of the spent units (the refiller's room and the recycle recipe are asked with it).</summary>
            public Item EmptySample;

            /// <summary>2.22.10 (§3.5): empties a pooled row for <paramref name="t"/> (as a new row: lists cleared, not reallocated).</summary>
            public void Reset(StockTarget t)
            {
                Target = t;
                Gap = default;
                Loose.Clear();
                Spares.Clear();
                Reserve = 0;
                Making = 0;
                Plan = null;
                Why = null;
                Wait = false;
                Empty = 0;
                EmptySample = null;
            }
        }

        /// <summary>A target's state for its journal line.</summary>
        private enum GapState { Met, Open, Stuck }

        /// <summary>The rows of the last count (empty away from home or with &lt;HomeFixes stock&gt; off).</summary>
        private static List<Row> rows => Mine.rows;
        /// <summary>Per target key: the state last said and since when the gap is open (for I6).</summary>
        private static Dictionary<string, (GapState State, double Since)> states => Mine.states;
        /// <summary>Spent fuel rods on the sub with no recycle path now, by name (SPEC §6.2: never scrapped, named for the summary).</summary>
        private static List<(string Name, int Count)> spentRods => Mine.spentRods;

        /// <summary>The rows of the last count (the monitor and the live check).</summary>
        internal static IReadOnlyList<Row> Rows => rows;

        /// <summary>Spent fuel rods on the sub that nothing aboard can recycle now (never auto-scrapped; P4's summary names them).</summary>
        public static IReadOnlyList<(string Name, int Count)> SpentRods => spentRods;

        /// <summary>The spent rods in the summary's words ("" when none): 「用完的燃料棒 28（放進拆解箱就會拆）」.</summary>
        public static string SpentRodsWords()
        {
            int total = spentRods.Sum(r => r.Count);
            return total == 0 ? "" : $"用完的燃料棒 {total}（放進拆解箱就會拆）";
        }

        /// <summary>The target's have counted now as the count does it (the live check compares it with its own walk of every item).</summary>
        internal static int HaveNow(StockTarget t)
        {
            var list = new List<Item>();
            int index = ReferenceEquals(slotsFor, Settings.Targets) ? slotsFor.FindIndex(x => x.Key == t.Key && x.Also == t.Also) : -1;
            if (index >= 0) { ItemsOf(index, t, list); } else { Candidates(t, list); }
            return list.Count(i => SpotOf(t, i) == Spot.SubStocked);
        }

        /// <summary>Since when a target's gap is open (NaN: met or unknown).</summary>
        internal static double OpenSince(StockTarget t) => states.TryGetValue(t.Key, out var s) && s.State != GapState.Met ? s.Since : double.NaN;

        /// <summary>
        /// Counts every target (at home with the station joined and &lt;HomeFixes stock&gt; on; otherwise the rows are empty,
        /// which is 2.22.0: no target known, no surplus, no gap). 2.22.7: the stock ledger's rows of this second when it counted
        /// lately (one count, StockLedger.TakeRows), else its own count; away from home with the ledger planning the sea's
        /// crafts, the life reserve is the ledger's (not cleared here).
        /// </summary>
        private static void Count(double now)
        {
            rows.Clear();
            spentRods.Clear();
            if (!Fixes.HomeStock.On || HomeScope.Station == null || !HomeScope.Joined)
            {
                if (!StockLedger.PlansAtSea) { lifeReserve.Clear(); }
                states.Clear();
                return;
            }
            lifeReserve.Clear();
            if (!StockLedger.TakeRows(rows)) { CountRows(rows, true, true, out _, out _, out _); }
            CountRods();
            if (Fixes.HomeCraft.On) { PlanAll(rows, now); }
            foreach (var row in rows) { Say(row, now); }
        }

        /// <summary>The crew the targets scale with: our living humans, bots we run and players, not the station's dwellers.</summary>
        internal static int CrewCount()
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.Removed && !c.IsDead && c.IsHuman && c.OnOurTeam() && !HomeScope.IsDweller(c) && (Config.IsManagedBot(c) || c.IsPlayer)) { n++; }
            }
            return n;
        }

        /// <summary>Scratch: the candidates of the target being counted (CountSub; reused).</summary>
        private static List<Item> countScratch => Mine.countScratch;
        /// <summary>Scratch: the spent rods' candidates (CountRods; reused).</summary>
        private static List<Item> rodScratch => Mine.rodScratch;
        /// <summary>The target <see cref="mayTarget"/> asks about (set right before each scan; the scan doesn't keep the test).</summary>
        private static ref StockTarget scanTarget => ref Mine.scanTarget;
        /// <summary>The prefab test of the target being scanned, made once (no delegate per scan).</summary>
        private static readonly Func<ItemPrefab, bool> mayTarget = p => PrefabMay(scanTarget, p);

        /// <summary>
        /// The items whose prefab can be the target's, into <paramref name="into"/> (cleared first): a superset tested item by
        /// item (2.22.7 W6: ItemScan.Candidates, the same set ItemIndex gave).
        /// </summary>
        private static void Candidates(StockTarget t, List<Item> into)
        {
            scanTarget = t;
            ItemScan.Candidates(mayTarget, into);
        }

        /// <summary>The items of one material, into a new list.</summary>
        private static List<Item> MaterialsOf(Identifier id)
        {
            var list = new List<Item>();
            ItemScan.OfPrefab(id, list);
            return list;
        }

        /// <summary>
        /// The prefab can be one of the target's (by its tags and the catalog's roles; a named target by identifier or tag, or by
        /// one of its <see cref="StockTarget.Also"/> names: 2.22.10.2 K5, the table's filter slot).
        /// </summary>
        internal static bool PrefabMay(StockTarget t, ItemPrefab p) => p != null && !ItemBans.Banned(p) && KindMay(t, p);

        /// <summary><see cref="PrefabMay"/> without the ban list: the part that stays the same all round.</summary>
        private static bool KindMay(StockTarget t, ItemPrefab p)
        {
            if (t.Variant.Length > 0)
            {
                if (Named(p, t.Variant)) { return true; }
                var also = t.Also;
                if (also == null) { return false; }
                for (int i = 0; i < also.Length; i++)
                {
                    if (Named(p, also[i])) { return true; }
                }
                return false;
            }
            var facts = ItemCatalog.Of(p);
            return t.Kind switch
            {
                StockKind.Suits => p.Tags.Contains(Tags.HeavyDivingGear) || facts?.Diving == true,
                StockKind.O2Tanks => p.Tags.Contains(Tags.OxygenSource),
                StockKind.WeldFuel => facts?.WeldingFuel == true,
                StockKind.Extinguish => p.Tags.Contains(ExtinguisherTag),
                StockKind.FuelRods => p.Tags.Contains(ReactorFuel.FuelTag),
                StockKind.Cells => facts?.Battery == true,
                _ => false,
            };
        }

        /// <summary>The prefab is <paramref name="name"/> by identifier or carries it as a tag.</summary>
        private static bool Named(ItemPrefab p, string name) => name.Length > 0 && (p.Identifier == name || p.Tags.Contains(IdOf(name)));

        /// <summary>
        /// The targets' names as identifiers, each made once (2.26.0: vanilla's ToIdentifier makes three objects and hashes the
        /// word, and the count asked it for every prefab and item).
        /// </summary>
        private static readonly Dictionary<string, Identifier> ids = new Dictionary<string, Identifier>(StringComparer.Ordinal);

        /// <summary>A target's name as an identifier.</summary>
        private static Identifier IdOf(string name) => ids.TryGetValue(name, out var id) ? id : ids[name] = name.ToIdentifier();

        /// <summary>The fire extinguisher's tag (vanilla tools.xml).</summary>
        private static readonly Identifier ExtinguisherTag = "fireextinguisher".ToIdentifier();

        /// <summary>
        /// The item is a usable one of the target (Readiness's recognition, SPEC §6.1): a suit any wearer can dive in, an oxygen
        /// tank at half or more, welding fuel, an extinguisher or a fuel rod not used up, a cell at half charge or more.
        /// </summary>
        internal static bool Usable(StockTarget t, Item item)
        {
            if (item == null || item.Removed || HomeScope.NotOurs(item) || !PrefabMay(t, item.Prefab)) { return false; }
            float percent = item.ConditionPercentage;
            if (t.Variant.Length > 0) { return item.Condition > 0f; }
            return t.Kind switch
            {
                StockKind.Suits => percent >= 1f && (item.HasTag(Tags.HeavyDivingGear) || item.AllowedSlots.Contains(InvSlotType.OuterClothes)),
                StockKind.O2Tanks or StockKind.Cells => percent >= 50f,
                // 2.22.7 review (ledger-8): with the ledger on, welding fuel counts from half full as Readiness counts it, and an
                // extinguisher above Empties' recycle line (a 4 % one is not stock); off: 2.22.6 (anything not used up).
                StockKind.WeldFuel when Fixes.StockLedger.On => percent >= 50f,
                StockKind.Extinguish when Fixes.StockLedger.On => percent > Empties.RecycleLine * 100f,
                _ => item.Condition > 0f,
            };
        }

        /// <summary>Where the item is for its target (<see cref="Spot"/>); a usable one only (<paramref name="anyCondition"/>: any).</summary>
        internal static Spot SpotOf(StockTarget t, Item item, bool anyCondition = false)
        {
            if ((!anyCondition && !Usable(t, item)) || item.Container?.GetComponent<Reactor>() != null) { return Spot.None; }
            if (item.GetRootInventoryOwner() is Character c)
            {
                if (c.IsDead || !c.OnOurTeam() || HomeScope.IsDweller(c)) { return Spot.None; }
                return HomeScope.Origin(item, quiet: true) == HomePlace.Station ? Spot.None : Spot.SubStocked;
            }
            var place = HomeScope.PlaceOf(item.Submarine);
            var origin = HomeScope.Origin(item, quiet: true);
            if (place == HomePlace.Sub)
            {
                if (origin == HomePlace.Station) { return Spot.None; }
                if (item.Container == null) { return Spot.SubLoose; }
                // A machine's output is loose; its input, the decon bin and (2.22.7 recheck 4, r4b-1) the players' sale pile are
                // someone's work in progress or for sale: neither stock nor anything to shelve.
                if (MachineOutput(item, out bool inMachine)) { return Spot.SubLoose; }
                return inMachine || DeconBins.IsBin(item.Container) || Storage.InSalePile(item) ? Spot.None : Spot.SubStocked;
            }
            if (place != HomePlace.Station || origin != HomePlace.Station || item.Container is not Item holder) { return Spot.None; }
            // A spare stored in the station's own cabinet, or (2.26.2) a crate standing there (17 of them held 37 good tanks and 3 fuel rods
            // nobody counted): never from a machine, a resident's workstation or the decon bin.
            var root = item.RootContainer ?? holder;
            bool cabinet = (root.GetComponent<Pickable>() == null || Storage.IsHomeStorage(root)) && Storage.MayTakeFrom(holder) && holder.GetComponent<Fabricator>() == null && holder.GetComponent<Deconstructor>() == null &&
                !HomeScope.IsHarborMachine(holder) && !DeconBins.IsBin(holder) && !Storage.InSalePile(item);
            return cabinet ? Spot.StationStocked : Spot.None;
        }

        /// <summary>
        /// The item lies in the output of an idle fabricator or deconstructor (finished, free to put away);
        /// <paramref name="inMachine"/>: it lies in one at all (input, or a running machine's output).
        /// </summary>
        private static bool MachineOutput(Item item, out bool inMachine)
        {
            inMachine = false;
            var holder = item.Container;
            if (holder?.GetComponent<Fabricator>() is Fabricator fab)
            {
                inMachine = true;
                return fab.fabricatedItem == null && item.ParentInventory == fab.OutputContainer?.Inventory;
            }
            if (holder?.GetComponent<Deconstructor>() is Deconstructor decon)
            {
                inMachine = true;
                return !decon.IsActive && item.ParentInventory == decon.OutputContainer?.Inventory;
            }
            return false;
        }

        /// <summary>
        /// The sub's spent fuel rods (≤ the recycle line, not loaded) that nothing aboard can recycle now: no recycle recipe, or
        /// its other ingredients (the uranium) aren't aboard. Never scrapped by CWP; the docked summary names them.
        /// </summary>
        private static void CountRods()
        {
            var rods = new StockTarget(StockKind.FuelRods, "", HomeSide.Sub, TargetScale.Fixed, 0f, 0, false, false, "");
            var stuck = new Dictionary<string, int>();
            Candidates(rods, rodScratch);
            foreach (var rod in rodScratch)
            {
                if (rod.Removed || rod.ConditionPercentage > Empties.RecycleLine * 100f || !WorldState.IsCrewSub(rod.Submarine ?? rod.GetRootInventoryOwner()?.Submarine)) { continue; }
                if (rod.Container?.GetComponent<Reactor>() != null || DeconBins.Holds(rod) || RecyclePath(rod.Prefab)) { continue; }
                stuck[rod.Name] = stuck.GetValueOrDefault(rod.Name) + 1;
            }
            spentRods.AddRange(stuck.Select(p => (p.Key, p.Value)));
        }

        /// <summary>The prefab has a recycle recipe whose other ingredients are aboard now (one set).</summary>
        private static bool RecyclePath(ItemPrefab prefab)
        {
            var found = Empties.RecycleOf(prefab);
            if (found == null) { return false; }
            var (recipe, spent) = found.Value;
            foreach (var req in recipe.RequiredItems.Where(r => r != spent))
            {
                int have = req.ItemPrefabs.Sum(p => MaterialsOf(p.Identifier)
                    .Count(i => !i.Removed && req.IsConditionSuitable(i.ConditionPercentage) && WorldState.IsCrewSub(i.Submarine ?? i.GetRootInventoryOwner()?.Submarine)));
                if (have < req.Amount) { return false; }
            }
            return true;
        }

        /// <summary>One "[CWP 庫存]" line when a target's state changes (met, open, stuck); the open time is kept for I6.</summary>
        private static void Say(Row row, double now)
        {
            var g = row.Gap;
            var t = row.Target;
            var state = g.Missing == 0 ? GapState.Met : g.Stuck ? GapState.Stuck : GapState.Open;
            bool known = states.TryGetValue(t.Key, out var last);
            double since = known && last.State != GapState.Met && state != GapState.Met ? last.Since : now;
            states[t.Key] = (state, since);
            if (known && last.State == state) { return; }
            if (!known && state == GapState.Met) { return; }
            string side = t.Side == HomeSide.Station ? "哨站" : "船上";
            Note(state switch
            {
                GapState.Met => $"{t.Label} 補齊了（{side} {g.Have}/{g.Want}）",
                GapState.Stuck => $"{t.Label} {side} {g.Have}/{g.Want}：家裡補不到（{(g.Lack.Length > 0 ? g.Lack : "沒有散落的、哨站沒有多的、也做不出來")}）",
                _ => $"{t.Label} {side} {g.Have}/{g.Want}：開始補（散落 {row.Loose.Count}、哨站可拿 {g.Drawable}、可做 {g.Craftable}）",
            });
        }
    }
}
