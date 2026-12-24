// 2.22.10 K3 (SPEC-2.22.10 §3.5, D-10.14, F-10): the count itself, moved out of StockTargets.Count.cs and written without
// LINQ, lambdas or per-count allocations (tools/hotpaths.txt). The same rows, in the same order, with the same numbers as
// 2.22.9's CountRows/CountSub/CountStation/Given/StationReserve. Rows come from a pool per target: a ledger row outlives
// its count (StockLedger.Row.Count is read back as "the last count" by the next FillTarget, and the docked view plans on
// the ledger's rows until its next pass), so each target has two ledger rows used in turn plus one for the docked view's
// own count. A row is only ever reused for the same target, so a closure that kept one (the craft offer's RowOpen) still
// names its target. Only when docked at home with the station joined does Refuel.StationStock() still build its lines
// (a list per count, at most two lines; Harbor and the restock share it).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The count itself: what every target has, loops only, rows pooled per target.</summary>
    internal static partial class StockTargets
    {
        /// <summary>One target's reusable rows.</summary>
        private sealed class RowSlots
        {
            /// <summary>[0] and [1]: the ledger's, used in turn; [2]: the docked view's own count (ledger off or stale).</summary>
            public readonly Row[] Rows = { new Row(), new Row(), new Row() };
            /// <summary>The ledger's row the next ledger count fills (0 or 1).</summary>
            public int Turn;
            /// <summary>The target's prefabs (made once: a target of the same list keeps its question).</summary>
            public ItemScan.PrefabFilter Prefabs;
        }

        /// <summary>The pool, by the target's index in <see cref="slotsFor"/>.</summary>
        private static List<RowSlots> slots => Mine.slots;
        /// <summary>The target list the pool was built for (a settings load makes a new list; the pool starts over).</summary>
        private static ref List<StockTarget> slotsFor => ref Mine.slotsFor;
        /// <summary>Scratch: the station's rows of a count (filled first: the sub draws above what the station keeps).</summary>
        private static List<Row> stationScratch => Mine.stationScratch;
        /// <summary>The station's spares fullest first (2.22.9's lambda, made once).</summary>
        private static readonly Comparison<Item> fullestFirst = (a, b) => b.ConditionPercentage.CompareTo(a.ConditionPercentage);

        /// <summary>
        /// 2.22.7 (K1): the ledger's count, into <paramref name="into"/> (cleared first): every sub target (at sea and in port:
        /// what is stocked on our subs or on our crew, what lies loose, and with <paramref name="station"/> the station's spares
        /// the sub may draw), then with <paramref name="station"/> the station's targets. The crew (bots and players, no
        /// dwellers), the suit target and our sub's reactors are what the targets scale with. 2.22.10: the ledger's rows.
        /// </summary>
        internal static void CountRows(List<Row> into, bool station, out int crew, out int suits, out int reactors) =>
            CountRows(into, station, false, out crew, out suits, out reactors);

        /// <summary>The count into the ledger's rows (<paramref name="own"/> false) or the docked view's own (true).</summary>
        private static void CountRows(List<Row> into, bool station, bool own, out int crew, out int suits, out int reactors)
        {
            into.Clear();
            crew = CrewCount();
            // 2.22.10.2 K5 (<StockFixes surgical>): the surgical rows are appended or taken away first (at most every 30 s, a new
            // target list only when they changed), so this count and the docked view count the same targets.
            SurgicalStock.Refresh(GameClock.Now);
            var targets = Settings.Targets;
            if (!ReferenceEquals(slotsFor, targets))
            {
                slots.Clear();
                slotsFor = targets;
            }
            suits = SuitTarget(targets, crew);
            reactors = CrewReactors();
            stationScratch.Clear();
            if (station && AnyStationTarget(targets)) { CountStation(targets, crew, suits, own); }
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Side == HomeSide.Sub) { into.Add(CountSub(i, targets[i], crew, suits, reactors, own)); }
            }
            for (int i = 0; i < stationScratch.Count; i++) { into.Add(Given(stationScratch[i], into)); }
        }

        /// <summary>
        /// The items the count looks at for the target at <paramref name="index"/>, into <paramref name="into"/> (cleared first): those
        /// of its prefabs. 2.26.0: without the other items with a tag of their own, which <see cref="Candidates"/> adds: Usable,
        /// Spent and PartlyFull all ask <see cref="PrefabMay"/> of the item's prefab first, so none of them ever counted.
        /// </summary>
        private static void ItemsOf(int index, StockTarget t, List<Item> into)
        {
            var s = SlotsAt(index);
            s.Prefabs ??= new ItemScan.PrefabFilter(p => KindMay(t, p), noBanned: true);
            ItemScan.OfPrefabs(s.Prefabs, into);
        }

        /// <summary>The pool's place for the target at <paramref name="index"/>.</summary>
        private static RowSlots SlotsAt(int index)
        {
            while (slots.Count <= index) { slots.Add(new RowSlots()); }
            return slots[index];
        }

        /// <summary>A pooled row for the target at <paramref name="index"/>, emptied (the ledger's next in turn, or the docked view's).</summary>
        private static Row PooledRow(int index, StockTarget t, bool own)
        {
            var s = SlotsAt(index);
            Row row;
            if (own) { row = s.Rows[2]; }
            else
            {
                row = s.Rows[s.Turn];
                s.Turn ^= 1;
            }
            row.Reset(t);
            return row;
        }

        /// <summary>The suit target the others scale with: the largest of the sub's suit targets for this crew, else the crew.</summary>
        private static int SuitTarget(List<StockTarget> targets, int crew)
        {
            bool any = false;
            int max = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (t.Kind != StockKind.Suits || t.Side != HomeSide.Sub) { continue; }
                int n = t.CountFor(crew, crew, 0);
                max = any ? Math.Max(max, n) : n;
                any = true;
            }
            return any ? max : crew;
        }

        /// <summary>The reactors on our crew's subs (the item scan's reactor bucket).</summary>
        private static int CrewReactors()
        {
            var list = ItemScan.Of(ScanBucket.Reactor);
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Removed && WorldState.IsCrewSub(list[i].Submarine)) { n++; }
            }
            return n;
        }

        /// <summary>Some target is the station's.</summary>
        private static bool AnyStationTarget(List<StockTarget> targets)
        {
            for (int i = 0; i < targets.Count; i++)
            {
                if (targets[i].Side == HomeSide.Station) { return true; }
            }
            return false;
        }

        /// <summary>A sub target: its usable ones stocked on the sub, the loose ones, and the station's spares above the station's reserve.</summary>
        private static Row CountSub(int index, StockTarget t, int crew, int suits, int reactors, bool own)
        {
            var row = PooledRow(index, t, own);
            int have = 0;
            ItemsOf(index, t, countScratch);
            for (int i = 0; i < countScratch.Count; i++)
            {
                var item = countScratch[i];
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
            int want = t.CountFor(crew, suits, reactors), reserve = row.Reserve = StationReserve(t, stationScratch), left = row.Spares.Count;
            int drawable = HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Restock, left, reserve, have > 0) ? Math.Max(0, left - reserve) : 0;
            row.Spares.Sort(fullestFirst);
            row.Gap = new StockGap(t, have, want, drawable, 0, "");
            return row;
        }

        /// <summary>
        /// The station's targets into <see cref="stationScratch"/>: its spares per machine (Refuel's lines: its oxygen machines,
        /// its others) plus &lt;Home reserveoxygen reservefuel&gt;. What the sub can give is filled in after the sub's rows
        /// (<see cref="Given"/>). The machines are Refuel's listed station machines (the count 2.22.9 took from ProbeMachines).
        /// </summary>
        private static void CountStation(List<StockTarget> targets, int crew, int suits, bool own)
        {
            var lines = Refuel.StationStock();
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (t.Side != HomeSide.Station) { continue; }
                bool oxygen = t.Kind == StockKind.O2Tanks;
                Refuel.StockLine line = null;
                for (int k = 0; k < lines.Count; k++)
                {
                    if (lines[k].Oxygen == oxygen) { line = lines[k]; break; }
                }
                int count = Refuel.StationMachines(oxygen);
                int want = count > 0 ? t.CountFor(crew, suits, count) + (oxygen ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel) : 0;
                var row = PooledRow(i, t, own);
                row.Gap = new StockGap(t, line?.Have ?? 0, want, 0, 0, "");
                if (line != null) { row.Spares.AddRange(line.SubSpares); }
                stationScratch.Add(row);
            }
        }

        /// <summary>A station row with what the sub can give it: the sub's loose spares that fit its machines, beyond the sub's own target.</summary>
        private static Row Given(Row row, List<Row> counted)
        {
            bool oxygen = row.Target.Kind == StockKind.O2Tanks;
            var kind = oxygen ? StockKind.O2Tanks : StockKind.FuelRods;
            Row sub = null;
            for (int i = 0; i < counted.Count; i++)
            {
                var r = counted[i];
                if (r.Target.Side == HomeSide.Sub && r.Target.Variant.Length == 0 && r.Target.Kind == kind) { sub = r; break; }
            }
            int spare = sub == null ? int.MaxValue : Math.Max(0, sub.Gap.Have - sub.Gap.Want);
            var g = row.Gap;
            row.Gap = new StockGap(row.Target, g.Have, g.Want, Math.Min(row.Spares.Count, spare), 0, "");
            return row;
        }

        /// <summary>
        /// 2.26.2: the station can spare this thing for the crew's own kit: more of its kind lie there than it keeps (a target's kind by
        /// the docked count and its reserve, anything else by the prefab and stationkeep), those a bot is already fetching left out.
        /// </summary>
        internal static bool StationSpares(Item item)
        {
            int left = 0, reserve = Settings.StationKeep;
            int row = rows.FindIndex(r => r.Target.Side == HomeSide.Sub && PrefabMay(r.Target, item.Prefab));
            if (row >= 0) { reserve = rows[row].Reserve; }
            else { ItemScan.OfPrefab(item.Prefab.Identifier, countScratch); }
            foreach (var spare in row >= 0 ? rows[row].Spares : countScratch)
            {
                if (spare.Removed || spare.Condition <= 0f || spare.GetRootInventoryOwner() is Character || HomeScope.LyingPlace(spare) != HomePlace.Station) { continue; }
                if (Storage.HoldsSpares(spare.Container) && Outfit.ReservedBy(spare) == null) { left++; }
            }
            return HomeScope.MayDraw(HomePlace.Station, HomePlace.Sub, DrawNeed.Restock, left, reserve, consumerHasUsable: true);
        }

        /// <summary>What the station keeps of a kind when the sub draws from it: its own target's count (with &lt;Home&gt;'s reserve), else stationkeep.</summary>
        private static int StationReserve(StockTarget t, List<Row> station)
        {
            Row own = null;
            if (t.Variant.Length == 0)
            {
                bool oxygen = t.Kind == StockKind.O2Tanks;
                for (int i = 0; i < station.Count; i++)
                {
                    var k = station[i].Target.Kind;
                    if (oxygen ? k == StockKind.O2Tanks : t.Kind == StockKind.FuelRods && k == StockKind.ReactorFuel) { own = station[i]; break; }
                }
            }
            return own != null && own.Gap.Want > 0 ? Math.Max(Settings.StationKeep, own.Gap.Want) : Settings.StationKeep;
        }
    }
}
