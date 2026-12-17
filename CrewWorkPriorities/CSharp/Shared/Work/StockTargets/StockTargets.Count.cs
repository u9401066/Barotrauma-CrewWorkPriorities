// 2.22.1 P3: counting the stocks per side (SPEC §6.1), at most every 5 s, from ItemIndex (only the items whose prefab can be
// the kind) and Refuel's station lines; each target's state change is one "[CWP 庫存]" line.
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
            /// <summary>Being made at a fabricator now (counted against the craft).</summary>
            public int Making;
            /// <summary>The craft plan (null: not crafted, or no plan was made).</summary>
            public CraftPlanner.Plan Plan;
            /// <summary>Why nothing can be started for an open gap now (null: something is under way or can start).</summary>
            public string Why;
            /// <summary>The reason is a wait (a fabricator in use, a player at it): not a fault for monitor I6.</summary>
            public bool Wait;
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
        internal static int HaveNow(StockTarget t) => Candidates(t).Count(i => SpotOf(t, i) == Spot.SubStocked);

        /// <summary>Since when a target's gap is open (NaN: met or unknown).</summary>
        internal static double OpenSince(StockTarget t) => states.TryGetValue(t.Key, out var s) && s.State != GapState.Met ? s.Since : double.NaN;

        /// <summary>
        /// Counts every target (at home with the station joined and &lt;HomeFixes stock&gt; on; otherwise the rows are empty,
        /// which is 2.22.0: no target known, no surplus, no gap).
        /// </summary>
        private static void Count(double now)
        {
            rows.Clear();
            spentRods.Clear();
            lifeReserve.Clear();
            if (!Fixes.HomeStock.On || HomeScope.Station == null || !HomeScope.Joined)
            {
                states.Clear();
                return;
            }
            int crew = Character.CharacterList.Count(c => !c.Removed && !c.IsDead && c.IsHuman && c.OnOurTeam() && !HomeScope.IsDweller(c) && (Config.IsManagedBot(c) || c.IsPlayer));
            var targets = Settings.Targets;
            int suits = targets.Where(t => t.Kind == StockKind.Suits && t.Side == HomeSide.Sub).Select(t => t.CountFor(crew, crew, 0)).DefaultIfEmpty(crew).Max();
            int reactors = ItemScan.Of(ScanBucket.Reactor).Count(i => !i.Removed && WorldState.IsCrewSub(i.Submarine));
            // The station's rows first (the sub draws above what the station keeps), their spares for the sub after the sub's.
            var station = targets.Any(t => t.Side == HomeSide.Station) ? CountStation(targets, crew, suits) : new List<Row>();
            foreach (var t in targets.Where(t => t.Side == HomeSide.Sub)) { rows.Add(CountSub(t, crew, suits, reactors, station)); }
            foreach (var row in station) { rows.Add(Given(row)); }
            CountRods();
            if (Fixes.HomeCraft.On) { PlanAll(now); }
            foreach (var row in rows) { Say(row, now); }
        }

        /// <summary>A sub target: its usable ones stocked on the sub, the loose ones, and the station's spares above the station's reserve.</summary>
        private static Row CountSub(StockTarget t, int crew, int suits, int reactors, List<Row> station)
        {
            var row = new Row { Target = t };
            int have = 0;
            foreach (var item in Candidates(t))
            {
                switch (SpotOf(t, item))
                {
                    case Spot.SubStocked: have++; break;
                    case Spot.SubLoose: if (!Fabrication.PlayerMade(item)) { row.Loose.Add(item); } break;
                    case Spot.StationStocked: row.Spares.Add(item); break;
                }
            }
            int want = t.CountFor(crew, suits, reactors);
            int reserve = StationReserve(t, station);
            int left = row.Spares.Count;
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
        private static Row Given(Row row)
        {
            bool oxygen = row.Target.Kind == StockKind.O2Tanks;
            var sub = rows.FirstOrDefault(r => r.Target.Side == HomeSide.Sub && r.Target.Variant.Length == 0 && r.Target.Kind == (oxygen ? StockKind.O2Tanks : StockKind.FuelRods));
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

        /// <summary>The items whose prefab can be the target's (ItemIndex: a superset, tested item by item).</summary>
        private static List<Item> Candidates(StockTarget t) => ItemIndex.Candidates($"cwpstock:{t.Key}", false, p => PrefabMay(t, p));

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
                _ => item.Condition > 0f,
            };
        }

        /// <summary>Where the item is for its target (<see cref="Spot"/>); a usable one only.</summary>
        internal static Spot SpotOf(StockTarget t, Item item)
        {
            if (!Usable(t, item) || item.Container?.GetComponent<Reactor>() != null) { return Spot.None; }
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
                // A machine's finished output is loose; its input (a player's ingredients, a deconstruct queue) and the decon
                // bin are someone's work in progress: neither stock nor anything to shelve.
                if (MachineOutput(item, out bool inMachine)) { return Spot.SubLoose; }
                return inMachine || DeconBins.IsBin(item.Container) ? Spot.None : Spot.SubStocked;
            }
            if (place != HomePlace.Station || origin != HomePlace.Station || item.Container is not Item holder) { return Spot.None; }
            // A spare stored in the station's own cabinet: never from a machine, a resident's workstation, a carried box or the decon bin.
            var root = item.RootContainer ?? holder;
            bool cabinet = root.GetComponent<Pickable>() == null && holder.GetComponent<Fabricator>() == null && holder.GetComponent<Deconstructor>() == null &&
                !HomeScope.IsHarborMachine(holder) && !DeconBins.IsBin(holder);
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
            foreach (var rod in Candidates(rods))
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
                int have = req.ItemPrefabs.Sum(p => ItemIndex.Candidates($"cwpmat:{p.Identifier}", false, q => q == p)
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
