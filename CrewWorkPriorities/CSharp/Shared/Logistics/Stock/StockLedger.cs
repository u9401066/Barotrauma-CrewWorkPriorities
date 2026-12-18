// 2.22.7 K1 (SPEC-2.22.7 §3.1, §3.2, §4.3; contract C0, signatures frozen): the stock ledger's rows and its read API. The
// count is StockLedger.Count.cs, the extra rows (battery, medicine, blood, storage, turrets) StockLedger.Extra.cs, the remedy
// choice and the needs StockLedger.Needs.cs, the ledger's own moves and crafts at sea StockLedger.Jobs.cs and
// StockLedger.Crafts.cs, the lines, the round line and the self-check accessors StockLedger.Explain.cs, the use per trip
// (D8) StockLedger.Usage.cs. App/Domains/LogisticsDomain calls Count (Detect) and Respond, App/BoardKinds.Logistics.cs wires
// Publish as a board-job source, K2's Empties reads Needs, K4's AmmoStock writes Turret rows, K3's salvage reads GapLives.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 庫存帳 (2.22.7 §3.1, design B1, &lt;StockFixes ledger&gt;): one target table (StockRules), one count at sea and in port, one
    /// writer of each stock's level and target (ShipLedger.Stock, ShipLedger.Want), and every gap a need with its remedies in
    /// order (move, refill, recycle, craft, salvage, advise, announce); the owning publisher turns the first possible one into
    /// a board job (§3.2). Calm only (ShipMode Cruising or Docked); the 2.22.6 crisis craft is the one exception.
    /// </summary>
    internal static partial class StockLedger
    {
        /// <summary>The ledger is in force: &lt;StockFixes ledger&gt; (off in a cwp_board legacy round).</summary>
        internal static bool On => Fixes.StockLedger.On;

        /// <summary>The console tag of the ledger's lines ("[CWP 庫存]", the 2.22.1 tag).</summary>
        private const string Tag = "庫存";
        /// <summary>Who sets the targets (StockWant.Source; self-check 物流 (d) and the readers' source).</summary>
        internal const string Source = "庫存帳";

        /// <summary>One stock as the ledger keeps it across counts (by StockId).</summary>
        internal sealed class Row
        {
            /// <summary>The stock.</summary>
            public StockId Id;
            /// <summary>Which side it is kept on.</summary>
            public HomeSide Side;
            /// <summary>The label in lines ("潛水衣").</summary>
            public string Label = "";
            /// <summary>The unit in lines ("個", "罐", "格").</summary>
            public string Unit = "個";
            /// <summary>The target row of this count (StockTargets' count, shared with the docked view); null for the extra rows.</summary>
            public StockTargets.Row Count;
            /// <summary>Usable ones now (the kind's unit).</summary>
            public float Have;
            /// <summary>The most there could be (+infinity: no limit known).</summary>
            public float Capacity = float.PositiveInfinity;
            /// <summary>The D5 / table base (the safety stock).</summary>
            public float Base;
            /// <summary>The fixed part on top of the use of one trip (StockTarget.Extra).</summary>
            public float Extra;
            /// <summary>Units used per hour at sea (D8 history, else the default rate).</summary>
            public float Rate;
            /// <summary>The rate comes from this campaign's history (D8), not the default.</summary>
            public bool RateKnown;
            /// <summary>Hours until the fastest listed remedy delivers (0 in port).</summary>
            public float Lead;
            /// <summary>The reorder point at sea (StockMath.ReorderPoint).</summary>
            public float Reorder;
            /// <summary>The top-up target in port and before departure (StockMath.Want).</summary>
            public float TopUp;
            /// <summary>The target in whole units this count: the top-up in port, the rounded reorder point at sea.</summary>
            public int Want;
            /// <summary>How many are missing now (0: met).</summary>
            public int Missing;
            /// <summary>Report only: its owner (MedicalCrafting, the blood bank) acts; the ledger raises no job for it.</summary>
            public bool ReportOnly;
            /// <summary>The ledger writes this row's level (false: another writer has it: the battery, the welding fuel's own rule).</summary>
            public bool WriteStock = true;
            /// <summary>The remedies in StockRules' order.</summary>
            public IReadOnlyList<RemedyKind> Remedies = Array.Empty<RemedyKind>();
            /// <summary>The first remedy possible now (None: none of them is).</summary>
            public RemedyKind First;
            /// <summary>Why the first remedy is what it is, in words (the lines and Explain).</summary>
            public string Why = "";
            /// <summary>The need of this count (raised every second while <see cref="Missing"/> &gt; 0).</summary>
            public Need Need;
            /// <summary>The need's remedies from the first possible one on (rebuilt only when the first one changes).</summary>
            public Remedy[] Ways = Array.Empty<Remedy>();
            /// <summary>The first remedy <see cref="Ways"/> was built for.</summary>
            public RemedyKind WaysFirst;
            /// <summary>The empty unit <see cref="Ways"/>' first Refill or Recycle remedy names (its entity id; 0: none), for Empties.</summary>
            public int WaysTarget;
            /// <summary>Expected lives one missing unit costs (Weights.ReserveLives*, A-7.13).</summary>
            public float LivesPerUnit;
            /// <summary>The order among rows (life-critical first, then by HomeValue).</summary>
            public float Value;
            /// <summary>Life-critical (its target's flag).</summary>
            public bool Life;
            /// <summary>The level written while the row lives (built at the count).</summary>
            public StockLevel Level;
            /// <summary>The target written while the row lives (built at the count).</summary>
            public StockWant Target;
            /// <summary>Game seconds of the count that last saw the row.</summary>
            public double SeenAt = double.NaN;
            /// <summary>Since when the gap is open (NaN: met).</summary>
            public double OpenSince = double.NaN;
            /// <summary>The state last said ("" none).</summary>
            public string Said = "";
            /// <summary>Game seconds of the last line about the row.</summary>
            public double SaidAt = double.NegativeInfinity;
            /// <summary>The have at the previous count at sea (NaN: none yet), for the use per trip.</summary>
            public float PrevHave = float.NaN;
            /// <summary>Units used this round at sea in a calm mode (A-7.1: the sum of the drops between counts).</summary>
            public float UsedCalm;
            /// <summary>Units used this round at sea in an incident mode (Alert, Combat, Flooding, Abandon).</summary>
            public float UsedIncident;
            /// <summary>Its use is kept in the campaign's history (a sub row of a fixed kind, not a turret or a storage zone).</summary>
            public bool Persist;
            /// <summary>Game seconds a job of the ledger's for the row was last offered or under way (NaN: never; self-check (b)).</summary>
            public double JobAt = double.NaN;
            /// <summary>2.22.7 review (ledger-10): the last count's craft plan for the row was made (docked: StockTargets' PlanAll).</summary>
            public bool PlanKnown;
            /// <summary>That plan had a batch to make (or one under way).</summary>
            public bool PlanCraftable;
            /// <summary>Units of the ledger's sea crafts started since the last count (ledger-11: not offered twice).</summary>
            public int StartedSinceCount;
            /// <summary>Why the ledger's job for the row waits now (a fabricator busy or a player at it; null: no wait).</summary>
            public string Wait;
        }

        /// <summary>The rows by stock (kept across counts, so a gap's open time and its lines carry over).</summary>
        private static readonly Dictionary<StockId, Row> byId = new Dictionary<StockId, Row>();
        /// <summary>The rows in order (life-critical first, then by value), the order of the needs and the jobs.</summary>
        private static readonly List<Row> order = new List<Row>();
        /// <summary>The target rows of the last count (StockTargets.Row; the docked view takes them, <see cref="TakeRows"/>).</summary>
        private static readonly List<StockTargets.Row> counted = new List<StockTargets.Row>();
        /// <summary>The turret rows K4's AmmoStock reported (by turret item id), each kept <see cref="TurretKeep"/> s after its last report.</summary>
        private static readonly Dictionary<int, (Item Turret, int Have, int Want, double At)> turrets = new Dictionary<int, (Item, int, int, double)>();
        /// <summary>A turret row is dropped this long (s) after AmmoStock last reported it.</summary>
        private const double TurretKeep = 30.0;

        /// <summary>The last count's rows in order (self-checks, cwp_ready, the purchase list).</summary>
        internal static IReadOnlyList<Row> All => order;

        /// <summary>Game seconds of the last count (NaN: none this round).</summary>
        internal static double CountedAt { get; private set; } = double.NaN;

        /// <summary>The crew the targets scaled with at the last count.</summary>
        internal static int Crew { get; private set; }

        /// <summary>The ledger's count is fresh for this long (s): two missed counts and the docked view counts itself again.</summary>
        private const double FreshFor = 10.0;

        /// <summary>The ledger is on and counted within <see cref="FreshFor"/> seconds (the docked view takes its rows; the welding fuel's writer hands over).</summary>
        private static bool Fresh(double now) => On && !double.IsNaN(CountedAt) && now >= CountedAt && now - CountedAt <= FreshFor;

        /// <summary>StockTargets (docked at home with the station joined and &lt;HomeFixes stock&gt; on) counts and plans with the ledger's rows.</summary>
        private static bool HomeCounts => Fixes.HomeStock.On && HomeScope.Station != null && HomeScope.Joined;

        /// <summary>
        /// StockTargets publishes the moves, draws and crafts now (its docked loop: home, &lt;HomeFixes loop&gt;); the ledger publishes
        /// none of its own then (never two owners, §3.2).
        /// </summary>
        internal static bool Covered => HomeCounts && HomeLoop.Mode == HomeMode.Docked && Fixes.DockedLoop.On;

        /// <summary>
        /// The ledger plans the crafts of its rows (D-7.4: &lt;HomeFixes craft&gt; governs at sea too) because StockTargets doesn't now
        /// (away from home, or the station not joined): StockTargets then leaves the life reserve to the ledger's plan.
        /// </summary>
        internal static bool PlansAtSea => On && Fixes.HomeCraft.On && !HomeCounts;

        /// <summary>A calm mode (Cruising or Docked, the 2.22.4 ship mode): the only modes the ledger's needs become work in.</summary>
        internal static bool Calm => ShipMode.Mode == ShipModeState.Docked || ShipMode.Mode == ShipModeState.Cruising;

        /// <summary>In port (ShipMode Docked): the targets are the top-ups, not the reorder points.</summary>
        private static bool InPort => ShipMode.Mode == ShipModeState.Docked;

        /// <summary>
        /// The docked view (§3.1): the target rows of the ledger's last count into <paramref name="into"/> (cleared first), so
        /// StockTargets plans and says with the one count; false (nothing taken) with the ledger off or its count stale.
        /// </summary>
        internal static bool TakeRows(List<StockTargets.Row> into)
        {
            if (into == null || !Fresh(Timing.TotalTime)) { return false; }
            into.Clear();
            into.AddRange(counted);
            return true;
        }

        /// <summary>
        /// The rows of one side as gaps (the docked view StockTargets reads, §3.1 "Docked view"), into <paramref name="into"/>
        /// (cleared first); the count. None with the ledger off.
        /// </summary>
        internal static int Rows(HomeSide side, List<StockGap> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (!On) { return 0; }
            foreach (var r in counted)
            {
                if (r.Target.Side == side) { into.Add(r.Gap); }
            }
            return into.Count;
        }

        /// <summary>
        /// The needs whose first possible remedy is <paramref name="remedy"/> (Empties takes Refill and Recycle, §3.2), into
        /// <paramref name="into"/> (cleared first); the count. None with the ledger off or outside the calm modes (the needs stay
        /// recorded, F3 and the round line, but nothing is published in an incident).
        /// </summary>
        internal static int Needs(RemedyKind remedy, List<Need> into)
        {
            if (into == null) { return 0; }
            into.Clear();
            if (!On || !Calm) { return 0; }
            foreach (var row in order)
            {
                if (row.Missing > 0 && !row.ReportOnly && row.First == remedy) { into.Add(row.Need); }
            }
            return into.Count;
        }

        /// <summary>
        /// B13 (K4's AmmoStock writes it, the row API is K1's): one turret's ammunition row: the rounds loaded and in its spare
        /// box(es) against the turret's target (loaded + AmmoStock's spare). Kept <see cref="TurretKeep"/> s after the last report.
        /// </summary>
        internal static void Turret(Item turret, int have, int want)
        {
            if (turret == null || turret.Removed || !On) { return; }
            turrets[turret.ID] = (turret, Math.Max(0, have), Math.Max(0, want), Timing.TotalTime);
        }

        /// <summary>
        /// S4 (K3's salvage reads it): the lives an item would prevent by closing a ledger gap (the gap row's lives per unit,
        /// §3.2); 0 when it closes none or the ledger is off.
        /// </summary>
        internal static float GapLives(ItemPrefab prefab)
        {
            if (prefab == null || !On) { return 0f; }
            float lives = 0f;
            foreach (var row in order)
            {
                if (row.Missing <= 0 || row.Side != HomeSide.Sub) { continue; }
                bool fits = row.Count != null ? StockTargets.PrefabMay(row.Count.Target, prefab)
                    : row.Id.Kind == StockKind.Medicine && row.Id.Variant != null && prefab.Identifier == row.Id.Variant;
                if (fits && row.LivesPerUnit > lives) { lives = row.LivesPerUnit; }
            }
            return lives;
        }

        /// <summary>The row of a stock (null: the ledger has none).</summary>
        internal static Row Of(StockId id) => byId.TryGetValue(id, out var row) ? row : null;

        /// <summary>A target's stock id: its kind, the station's entity on the station's side (0: the sub), its variant.</summary>
        internal static StockId IdOf(StockTarget t) =>
            new StockId(t.Kind, t.Side == HomeSide.Station ? HomeScope.Station?.ID ?? 1 : 0, t.Variant.Length > 0 ? t.Variant : null);

        /// <summary>Round start: no rows, no turrets, no jobs, no use, no lines (the history file is ConsumptionFile's).</summary>
        internal static void Reset()
        {
            byId.Clear();
            order.Clear();
            counted.Clear();
            turrets.Clear();
            CountedAt = HaveAt = double.NaN;
            Crew = 0;
            nextCount = nextSlow = 0;
            fuelMemoAt = double.NaN;
            fuelMemo = false;
            ResetJobs();
            ResetUsage();
            ResetLines();
            PurchaseList.Reset();
        }
    }
}
