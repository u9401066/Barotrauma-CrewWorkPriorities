// 2.22.1 P3: counting the stocks per side (SPEC §6.1), at most every 5 s, from the item scan (only the items whose prefab can
// be the kind) and Refuel's station lines; each target's state change is one "[CWP 庫存]" line.
// 2.22.7 K1 (SPEC-2.22.7 §3.1 "Docked view", W6, <StockFixes ledger>): the count itself is CountRows, which the stock ledger
// runs at sea and in port (StockLedger.Count); docked at home this module takes the ledger's rows (one count) and plans and
// says as in 2.22.6. With the ledger off, or its rows stale, it counts itself (2.22.6). ItemIndex's candidates became
// ItemScan.Candidates (the same superset, without ItemIndex's copy of the world).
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
            /// <summary>The station's own, stored in one of its fixed containers: a spare the sub may draw above the reserve.</summary>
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
        }

        /// <summary>A target's state for its journal line.</summary>
        private enum GapState { Met, Open, Stuck }

        /// <summary>The rows of the last count (empty away from home or with &lt;HomeFixes stock&gt; off).</summary>
        private static readonly List<Row> rows = new List<Row>();
        /// <summary>Per target key: the state last said and since when the gap is open (for I6).</summary>
        private static readonly Dictionary<string, (GapState State, double Since)> states = new Dictionary<string, (GapState, double)>();
        /// <summary>Spent fuel rods on the sub with no recycle path now, by name (SPEC §6.2: never scrapped, named for the summary).</summary>
        private static readonly List<(string Name, int Count)> spentRods = new List<(string, int)>();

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

        /// <summary>The target's have counted now through the index (the live check compares it with its own walk of every item).</summary>
        internal static int HaveNow(StockTarget t)
        {
            var list = new List<Item>();
            Candidates(t, list);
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
            if (!StockLedger.TakeRows(rows)) { CountRows(rows, true, out _, out _, out _); }
            CountRods();
            if (Fixes.HomeCraft.On) { PlanAll(rows, now); }
            foreach (var row in rows) { Say(row, now); }
        }

        /// <summary>
        /// 2.22.7 (K1): the count itself, into <paramref name="into"/> (cleared first): every sub target (at sea and in port: what
        /// is stocked on our subs or on our crew, what lies loose, and with <paramref name="station"/> the station's spares the
        /// sub may draw), then with <paramref name="station"/> the station's targets. The crew (bots and players, no dwellers),
        /// the suit target and our sub's reactors are what the targets scale with. 2.22.6's count, unchanged.
        /// </summary>
        internal static void CountRows(List<Row> into, bool station, out int crew, out int suits, out int reactors)
        {
            into.Clear();
            crew = CrewCount();
            var targets = Settings.Targets;
            int c = crew;
            suits = targets.Where(t => t.Kind == StockKind.Suits && t.Side == HomeSide.Sub).Select(t => t.CountFor(c, c, 0)).DefaultIfEmpty(crew).Max();
            reactors = ItemScan.Of(ScanBucket.Reactor).Count(i => !i.Removed && WorldState.IsCrewSub(i.Submarine));
            // The station's rows first (the sub draws above what the station keeps), their spares for the sub after the sub's.
            var stationRows = station && targets.Any(t => t.Side == HomeSide.Station) ? CountStation(targets, crew, suits) : new List<Row>();
            foreach (var t in targets)
            {
                if (t.Side == HomeSide.Sub) { into.Add(CountSub(t, crew, suits, reactors, stationRows)); }
            }
            foreach (var row in stationRows) { into.Add(Given(row, into)); }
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

        /// <summary>A sub target: its usable ones stocked on the sub, the loose ones, and the station's spares above the station's reserve.</summary>
        private static Row CountSub(StockTarget t, int crew, int suits, int reactors, List<Row> station)
        {
            var row = new Row { Target = t };
            int have = 0;
            Candidates(t, countScratch);
            foreach (var item in countScratch)
            {
                switch (SpotOf(t, item))
                {
                    case Spot.SubStocked: have++; break;
                    case Spot.SubLoose: if (!Fabrication.PlayerMade(item)) { row.Loose.Add(item); } break;
                    case Spot.StationStocked: row.Spares.Add(item); break;
                    default:
                        if (Spent(t, item)) { row.Empty++; row.EmptySample ??= item; }
                        break;
                }
            }
            have += PartlyFull(t, countScratch); // 2.22.7 recheck 2 (r2a-6): partly used welding fuel tanks (StockTargets.Sea.cs).
            int want = t.CountFor(crew, suits, reactors), reserve = row.Reserve = StationReserve(t, station), left = row.Spares.Count;
            int drawable = HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Restock, left, reserve, have > 0) ? Math.Max(0, left - reserve) : 0;
            row.Spares.Sort((a, b) => b.ConditionPercentage.CompareTo(a.ConditionPercentage));
            row.Gap = new StockGap(t, have, want, drawable, 0, "");
            return row;
        }

        /// <summary>
        /// The station's targets: its spares per machine (Refuel's lines: its oxygen machines, its others) plus &lt;Home
        /// reserveoxygen reservefuel&gt;. What the sub can give is filled in after the sub's rows (<see cref="Given"/>).
        /// </summary>
        private static List<Row> CountStation(List<StockTarget> targets, int crew, int suits)
        {
            var list = new List<Row>();
            var lines = Refuel.StationStock();
            var machines = Refuel.ProbeMachines().Where(m => m.Place == HomePlace.Station && !m.Machine.Removed).ToList();
            foreach (var t in targets.Where(t => t.Side == HomeSide.Station))
            {
                bool oxygen = t.Kind == StockKind.O2Tanks;
                var line = lines.FirstOrDefault(l => l.Oxygen == oxygen);
                int count = machines.Count(m => m.Oxygen == oxygen);
                int want = count > 0 ? t.CountFor(crew, suits, count) + (oxygen ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel) : 0;
                var row = new Row { Target = t, Gap = new StockGap(t, line?.Have ?? 0, want, 0, 0, "") };
                if (line != null) { row.Spares.AddRange(line.SubSpares); }
                list.Add(row);
            }
            return list;
        }

        /// <summary>A station row with what the sub can give it: the sub's loose spares that fit its machines, beyond the sub's own target.</summary>
        private static Row Given(Row row, List<Row> counted)
        {
            bool oxygen = row.Target.Kind == StockKind.O2Tanks;
            var sub = counted.FirstOrDefault(r => r.Target.Side == HomeSide.Sub && r.Target.Variant.Length == 0 && r.Target.Kind == (oxygen ? StockKind.O2Tanks : StockKind.FuelRods));
            int spare = sub == null ? int.MaxValue : Math.Max(0, sub.Gap.Have - sub.Gap.Want);
            var g = row.Gap;
            row.Gap = new StockGap(row.Target, g.Have, g.Want, Math.Min(row.Spares.Count, spare), 0, "");
            return row;
        }

        /// <summary>What the station keeps of a kind when the sub draws from it: its own target's count (with &lt;Home&gt;'s reserve), else stationkeep.</summary>
        private static int StationReserve(StockTarget t, List<Row> station)
        {
            bool oxygen = t.Kind == StockKind.O2Tanks;
            var own = t.Variant.Length > 0 ? null : station.FirstOrDefault(r => oxygen ? r.Target.Kind == StockKind.O2Tanks : t.Kind == StockKind.FuelRods && r.Target.Kind == StockKind.ReactorFuel);
            return own != null && own.Gap.Want > 0 ? Math.Max(Settings.StationKeep, own.Gap.Want) : Settings.StationKeep;
        }

        /// <summary>Scratch: the candidates of the target being counted (CountSub; reused).</summary>
        private static readonly List<Item> countScratch = new List<Item>();
        /// <summary>Scratch: the spent rods' candidates (CountRods; reused).</summary>
        private static readonly List<Item> rodScratch = new List<Item>();
        /// <summary>The target <see cref="mayTarget"/> asks about (set right before each scan; the scan doesn't keep the test).</summary>
        private static StockTarget scanTarget;
        /// <summary>The material <see cref="mayMaterial"/> asks about (set right before each scan).</summary>
        private static Identifier scanMaterial;
        /// <summary>The prefab test of the target being scanned, made once (no delegate per scan).</summary>
        private static readonly Func<ItemPrefab, bool> mayTarget = p => PrefabMay(scanTarget, p);
        /// <summary>The prefab test of the material being scanned, made once.</summary>
        private static readonly Func<ItemPrefab, bool> mayMaterial = p => p.Identifier == scanMaterial;

        /// <summary>
        /// The items whose prefab can be the target's, into <paramref name="into"/> (cleared first): a superset tested item by
        /// item (2.22.7 W6: ItemScan.Candidates, the same set ItemIndex gave).
        /// </summary>
        private static void Candidates(StockTarget t, List<Item> into)
        {
            scanTarget = t;
            ItemScan.Candidates(mayTarget, into);
        }

        /// <summary>
        /// The items of one material, into a new list. 2.22.7 review (ledger-3): ItemScan.Candidates is a superset (every item
        /// with a tag of its own, such as a player's placing, comes with it), so each one is tested again by its identifier.
        /// </summary>
        private static List<Item> MaterialsOf(Identifier id)
        {
            var list = new List<Item>();
            scanMaterial = id;
            ItemScan.Candidates(mayMaterial, list);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Prefab?.Identifier != id) { list.RemoveAt(i); }
            }
            return list;
        }

        /// <summary>The prefab can be one of the target's (by its tags and the catalog's roles; a named target by identifier or tag).</summary>
        internal static bool PrefabMay(StockTarget t, ItemPrefab p)
        {
            if (p == null || ItemBans.Banned(p)) { return false; }
            if (t.Variant.Length > 0) { return p.Identifier == t.Variant || p.Tags.Contains(t.Variant.ToIdentifier()); }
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

        /// <summary>The fire extinguisher's tag (vanilla tools.xml).</summary>
        private static readonly Identifier ExtinguisherTag = "fireextinguisher".ToIdentifier();

        /// <summary>
        /// The item is a usable one of the target (Readiness's recognition, SPEC §6.1): a suit any wearer can dive in, an oxygen
        /// tank at half or more, welding fuel, an extinguisher or a fuel rod not used up, a cell at half charge or more.
        /// </summary>
        internal static bool Usable(StockTarget t, Item item)
        {
            if (item == null || item.Removed || item.Illegitimate || !PrefabMay(t, item.Prefab)) { return false; }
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
            // A spare stored in the station's own cabinet: never from a machine, a resident's workstation, a carried box or the decon bin.
            var root = item.RootContainer ?? holder;
            bool cabinet = root.GetComponent<Pickable>() == null && holder.GetComponent<Fabricator>() == null && holder.GetComponent<Deconstructor>() == null &&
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
