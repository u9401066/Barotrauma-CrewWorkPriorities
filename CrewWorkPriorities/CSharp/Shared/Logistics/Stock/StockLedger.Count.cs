// 2.22.7 K1 (SPEC-2.22.7 §3.1 "Count" and "Writes", §11): the count, at most every 5 s (Cadence), at sea and in port, from
// StockTargets.CountRows (the 2.22.6 count over ItemScan.Candidates: one count for the ledger and the docked view), and the
// writes every second: each row's level (one writer per StockId, I7; the welding fuel's level is DamageControl's amount rule,
// written here once the ledger counts) and its target (ShipLedger.Want). Count is a hot path (tools/hotpaths.txt): no LINQ,
// no lambda, no allocation in its body.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ledger's count, its target and reorder arithmetic, and its writes into the ship's ledger.</summary>
    internal static partial class StockLedger
    {
        /// <summary>The rows are counted at most this often (s, §3.1).</summary>
        private const double CountEvery = 5.0;
        /// <summary>The medicine, blood and storage rows are counted at most this often (s, §11 "Storage room rows").</summary>
        private const double SlowEvery = 30.0;
        /// <summary>Game seconds of the next count and of the next slow count (Cadence).</summary>
        private static ref double nextCount => ref Mine.nextCount;
        private static ref double nextSlow => ref Mine.nextSlow;
        /// <summary>The count's own perf slot (§11: at most 1 ms a pass).</summary>
        private static readonly Perf.Slot countPerf = Perf.Own("庫存帳");
        /// <summary>
        /// 2.22.10 audit (perf-2): the rows' count alone (StockTargets.CountRows, allocation-free since 2.22.10), a part of
        /// <see cref="countPerf"/>: the 庫存 line's 重算. The whole pass (the 30 s slow rows, PlanSea at sea) stays in 庫存帳.
        /// </summary>
        private static readonly Perf.Slot rowsPerf = Perf.Part("庫存重算");
        /// <summary>Scratch: the target rows of a count.</summary>
        private static List<StockTargets.Row> scratchRows => Mine.scratchRows;
        /// <summary>Scratch: the rows to drop after a count.</summary>
        private static readonly List<Row> unseen = new List<Row>();
        /// <summary>Game seconds the welding fuel hand-over was decided for, and the decision (one answer per second for both writers).</summary>
        private static ref double fuelMemoAt => ref Mine.fuelMemoAt;
        /// <summary>The ledger writes the welding fuel's level this second (see <see cref="WritesWeldFuel"/>).</summary>
        private static ref bool fuelMemo => ref Mine.fuelMemo;

        /// <summary>
        /// The welding fuel's single writer (I7): true when the ledger writes StockKind.WeldFuel this second (on, and counted within
        /// 10 s), so DamageControl.LedgerHull doesn't. Decided once per second, whoever asks first.
        /// </summary>
        internal static bool WritesWeldFuel(double now)
        {
            if (now != fuelMemoAt)
            {
                fuelMemoAt = now;
                fuelMemo = Fresh(now);
            }
            return fuelMemo;
        }

        /// <summary>
        /// From the ship picture (once a second, the authority): counts at most every 5 s (Cadence), then writes each row's level and
        /// target into the ledger (one writer per StockId, I7). Nothing with the ledger off.
        /// </summary>
        internal static void Count(double now)
        {
            if (!On || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            bool fuel = WritesWeldFuel(now);
            WatchMode(now);
            if (Cadence.Due(ref nextCount, now, CountEvery))
            {
                long started = Perf.Begin();
                try { Recount(now); }
                finally { Perf.End(countPerf, started); }
            }
            for (int i = 0; i < order.Count; i++)
            {
                var row = order[i];
                if (row.WriteStock) { ShipLedger.Stock(row.Level); }
                ShipLedger.Want(row.Target);
            }
            if (fuel) { ShipLedger.Stock(DamageControl.WeldFuelLevel(now)); }
        }

        /// <summary>
        /// One count: the target rows (both sides with the station joined), the medicine, blood and storage rows every 30 s, the
        /// battery and the turrets; rows no longer there are dropped; at sea the crafts are planned (PlansAtSea); then each row's
        /// first possible remedy, its need and its line; the order; the use since the last count.
        /// </summary>
        private static void Recount(double now)
        {
            bool station = HomeScope.Station != null && HomeScope.Joined;
            HaveAt = now; // recheck 5 (r5a-4): the rows' Have below is this count's (StockLedger.Spend.cs).
            long rowsStarted = Perf.Begin();
            int crew;
            try { StockTargets.CountRows(scratchRows, station, out crew, out _, out _); }
            finally { Perf.End(rowsPerf, rowsStarted); }
            Crew = crew;
            bool port = InPort;
            float trip = TripHoursNow();
            counted.Clear();
            foreach (var r in scratchRows)
            {
                counted.Add(r);
                FillTarget(RowFor(IdOf(r.Target)), r, port, trip, now);
            }
            StockTargets.GiveAgain(counted);
            if (Cadence.Due(ref nextSlow, now, SlowEvery)) { CountSlow(port, trip, now); }
            CountBattery(now);
            CountTurrets(port, trip, now);
            DropUnseen(now);
            if (PlansAtSea && counted.Count > 0) { StockTargets.PlanSea(counted, now); }
            claimed = null;
            foreach (var row in order)
            {
                Decide(row, now);
                Say(row, now);
                SayPlaces(row);
            }
            order.Sort(byOrder);
            Usage(now);
            CountedAt = now;
            PurchaseList.Step(now);
        }

        /// <summary>A valid per-reactor reserve with no station reactor. Never masks a broken fixed or ship target.</summary>
        internal static bool IdleRodReserve(StockTarget target, int wanted, int reactors) =>
            target.Side == HomeSide.Station && target.Kind == StockKind.FuelRods && target.Scale == TargetScale.PerMachine &&
            target.Per > 0f && target.Extra == 0 && wanted == 0 && reactors == 0;

        /// <summary>The row of a stock, made on first sight (and added to the order).</summary>
        private static Row RowFor(StockId id)
        {
            if (byId.TryGetValue(id, out var row)) { return row; }
            row = new Row { Id = id };
            byId[id] = row;
            order.Add(row);
            return row;
        }

        /// <summary>
        /// A target row (StockTargets' count): its have and D5 base, the rate (D8, else the default), the lead, the reorder point
        /// and the top-up, the whole-unit target of this mode written back into the shared gap (the docked view sees it).
        /// </summary>
        private static void FillTarget(Row row, StockTargets.Row r, bool port, float trip, double now)
        {
            var t = r.Target;
            // 2.22.7 review (ledger-10): the last count's plan (the docked PlanAll runs after this count's choice): a plan made
            // that found no batch keeps a docked craft from counting as possible; no plan yet keeps 2.22.6's "home plans it".
            var last = row.Count;
            row.PlanKnown = last?.Plan != null && last.Target.Key == t.Key;
            row.PlanCraftable = row.PlanKnown && last.Plan.Ok && (last.Gap.Craftable > 0 || last.Making > 0);
            row.StartedSinceCount = 0;
            row.Count = r;
            row.Side = t.Side;
            row.Label = t.Label.Length > 0 ? t.Label : t.Kind.ToString();
            row.Unit = t.Kind == StockKind.WeldFuel ? "罐" : "個";
            row.Life = t.LifeCritical;
            row.Remedies = StockRules.Remedies(t.Kind, t.Side);
            // No local consumers means no transfer, even when the boat has reactors. Keep the row and its remedy for I6.
            row.ReportOnly = t.Side == HomeSide.Station && IdleRodReserve(t, r.Gap.Want, Harbor.StationReactors);
            row.Persist = t.Side == HomeSide.Sub;
            // The welding fuel's level is the points rule (DamageControl.WeldFuelLevel), written as its own (WritesWeldFuel).
            row.WriteStock = t.Kind != StockKind.WeldFuel;
            row.Have = r.Gap.Have;
            row.Capacity = float.PositiveInfinity;
            row.Base = r.Gap.Want;
            row.Extra = t.Extra;
            Arithmetic(row, port, trip, t.Side == HomeSide.Sub);
            r.Gap = new StockGap(t, r.Gap.Have, row.Want, r.Gap.Drawable, 0, "");
            row.LivesPerUnit = LivesOf(t.Kind, row.Have);
            row.Value = HomeValue.OfStock(HomeTask.Stock, t.Kind, r.Gap.Have, row.Want);
            Finish(row, t.Kind == StockKind.WeldFuel ? Weights.Default.WeldFuelPerTank : 1f, now);
        }

        /// <summary>
        /// The row's rate (the campaign's history, else StockRules.DefaultRate; 0 for the station's side and with no history kept),
        /// lead (hours, 0 in port), reorder point (rate × lead + base), top-up (max(base, ⌈rate × trip⌉ + extra)) and its whole-unit
        /// target and missing count for this mode (APPROX A-7.2). 2.26.0: what lasts and lies about aboard isn't missing
        /// (<see cref="LooseOnes"/>); <see cref="Row.Have"/> stays what is stocked: the surplus, and with it a sale, reads it.
        /// </summary>
        private static void Arithmetic(Row row, bool port, float trip, bool used)
        {
            float rate = used && row.Persist ? ConsumptionFile.Rate(row.Id) : float.NaN;
            row.RateKnown = !float.IsNaN(rate);
            row.Rate = row.RateKnown ? Math.Max(0f, rate) : used ? StockRules.DefaultRate(row.Id.Kind, Weights.Default) : 0f;
            row.Lead = port ? 0f : LeadHours(row.Remedies, trip);
            row.Reorder = StockMath.ReorderPoint(row.Rate, row.Lead, row.Base);
            row.TopUp = StockMath.Want(row.Base, row.Rate, trip, row.Extra);
            row.Want = port ? (int)Math.Ceiling(row.TopUp) : (int)Math.Floor(row.Reorder + 0.5f);
            row.Missing = Math.Max(0, row.Want - (int)Math.Floor(row.Have) - LooseOnes(row));
        }

        /// <summary>
        /// Units of a lasting stock (suits) that lie about aboard: they are here, and putting them away is the floor sweep's; 0 for
        /// anything else, whose loose units the ledger moves itself (play 12-23: "10/12", "restocked 12/12", "11/12" within four
        /// minutes, about 16 suits that never left the boat: the line followed the tidying).
        /// </summary>
        private static int LooseOnes(Row row) => StockRules.Lasting(row.Id.Kind) ? row.Count?.Loose.Count ?? 0 : 0;

        /// <summary>The row's level and target as written each second (the target in the kind's unit: points for welding fuel).</summary>
        private static void Finish(Row row, float scale, double now)
        {
            row.SeenAt = now;
            row.Level = new StockLevel(row.Id, row.Have * scale, row.Capacity * scale, -row.Rate * scale / 3600f, Basis.Known, now);
            row.Target = new StockWant(row.Id, row.TopUp * scale, row.Reorder * scale, row.Rate * scale, row.Lead,
                row.Rate > 0f ? Basis.Estimated : Basis.Known, Source, now);
        }

        /// <summary>
        /// Hours until the fastest listed remedy delivers one unit at sea (APPROX A-7.2: a move or a load 60 s, a refill 100 s
        /// (vanilla's shelf: +1 condition a second, containers.xml oxygentankshelf2), a recycle 65 s (5 s at the fabricator,
        /// tools.xml, plus the walk), a craft 120 s); a row whose only remedies are advice or an announcement waits a trip.
        /// </summary>
        private static float LeadHours(IReadOnlyList<RemedyKind> remedies, float trip)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < remedies.Count; i++)
            {
                float s = remedies[i] switch
                {
                    RemedyKind.Move or RemedyKind.Load or RemedyKind.DeconBin or RemedyKind.SalePile => 60f,
                    RemedyKind.Refill => 100f,
                    RemedyKind.Recycle => 65f,
                    RemedyKind.Craft => 120f,
                    _ => float.PositiveInfinity,
                };
                if (s < best) { best = s; }
            }
            return float.IsInfinity(best) ? Math.Max(0f, trip) : best / 3600f;
        }

        /// <summary>
        /// Expected lives one missing unit costs (A-7.13, Weights): a suit below one per crew member 0.05, an oxygen tank below
        /// one per crew member 0.02, welding fuel 0.02, anything else 0.005.
        /// </summary>
        private static float LivesOf(StockKind kind, float have)
        {
            var w = Weights.Default;
            return kind switch
            {
                StockKind.Suits => have < Crew ? w.ReserveLivesSuits : w.ReserveLivesOther,
                StockKind.O2Tanks => have < Crew ? w.ReserveLivesO2Tanks : w.ReserveLivesOther,
                StockKind.WeldFuel => w.ReserveLivesWeldFuel,
                _ => w.ReserveLivesOther,
            };
        }

        /// <summary>The trip length the top-ups are for: the mean of the last trips (D8), else &lt;StockFixes triphours&gt;.</summary>
        private static float TripHoursNow()
        {
            float h = ConsumptionFile.TripHours();
            return float.IsNaN(h) || h <= 0f ? Fixes.TripHours.Value : h;
        }

        /// <summary>
        /// Drops the rows not seen lately: a target or turret row not in this count, a medicine, blood, storage or surgical report
        /// row not in the last slow count (they are counted every 30 s), a battery row once the battery's level is gone.
        /// </summary>
        private static void DropUnseen(double now)
        {
            unseen.Clear();
            foreach (var row in order)
            {
                // 2.22.10.2 K5: a surgical report row is a slow row; with <StockFixes surgical> off it goes at once.
                bool report = SurgicalReport(row);
                bool slow = row.Id.Kind is StockKind.Medicine or StockKind.Blood or StockKind.Storage || report;
                if (double.IsNaN(row.SeenAt) || now - row.SeenAt > (slow ? SlowEvery + CountEvery * 2 : 0.5) || (report && !Fixes.StockSurgical.On)) { unseen.Add(row); }
            }
            foreach (var row in unseen)
            {
                byId.Remove(row.Id);
                order.Remove(row);
            }
            unseen.Clear();
        }

        /// <summary>The rows' order: life-critical first, then by value, then by id (deterministic).</summary>
        private static readonly Comparison<Row> byOrder = CompareRows;

        /// <summary>Life-critical first, the higher value first, then kind, scope and variant.</summary>
        private static int CompareRows(Row a, Row b)
        {
            if (a.Life != b.Life) { return a.Life ? -1 : 1; }
            int v = b.Value.CompareTo(a.Value);
            if (v != 0) { return v; }
            int k = a.Id.Kind.CompareTo(b.Id.Kind);
            if (k != 0) { return k; }
            int s = a.Id.Scope.CompareTo(b.Id.Scope);
            return s != 0 ? s : string.CompareOrdinal(a.Id.Variant, b.Id.Variant);
        }
    }
}
