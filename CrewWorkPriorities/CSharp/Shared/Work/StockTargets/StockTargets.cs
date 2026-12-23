// 2.22.1 P3 stock targets (SPEC §6): the module, its once-a-second step and the read API the others use (Gaps, Reserved,
// TryCraftFor are the contract's frozen signatures). Counting is StockTargets.Count.cs, the move and draw jobs .Jobs.cs, the
// crafting .Craft.cs and .Orders.cs, the settings .Settings.cs.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 庫存目標 (2.22.1, SPEC §6): docked at home, every stock is brought to its target (design D5): spares moved to their
    /// home, then crafted when the materials are there and no life-critical target needs them. The gaps are what the
    /// departure readiness, the docked summary and monitor I6 read.
    /// </summary>
    internal static partial class StockTargets
    {
        /// <summary>The module: its step, its round reset and its settings element (&lt;HomeStock&gt;).</summary>
        internal static Module Register() => new Module("庫存目標")
        {
            Tick = (m, c) => Step(),
            Reset = Reset,
            Sections = new[] { new SettingsSection("HomeStock", Settings.Load) },
        };

        /// <summary>The console tag of every line ("[CWP 庫存]", SPEC §8.5).</summary>
        private const string Tag = "庫存";
        /// <summary>The step runs at most this often (game seconds).</summary>
        private const double StepEvery = 1.0;
        /// <summary>The stocks are counted at most this often (SPEC §6.1).</summary>
        private const double CountEvery = 5.0;
        /// <summary>New jobs are looked for at most this often.</summary>
        private const double PlanEvery = 5.0;

        /// <summary>Game seconds of the next step, count and job pass.</summary>
        private static ref double nextStep => ref Mine.nextStep;
        private static ref double nextCount => ref Mine.nextCount;
        private static ref double nextPlan => ref Mine.nextPlan;

        /// <summary>Every target's gap on a side as of the last count (met targets included); appended to <paramref name="into"/>.</summary>
        public static void Gaps(HomeSide side, List<StockGap> into)
        {
            if (into == null) { return; }
            foreach (var row in rows)
            {
                if (row.Target.Side == side) { into.Add(row.Gap); }
            }
        }

        /// <summary>
        /// Materials a life-critical target reserves (D5): the count of <paramref name="identifier"/> no other craft or
        /// request may use (never more than there are).
        /// </summary>
        public static int Reserved(string identifier) =>
            string.IsNullOrEmpty(identifier) ? 0 : lifeReserve.TryGetValue(identifier.ToIdentifier(), out int n) ? n : 0;

        /// <summary>
        /// A player's "!做 / !craft": plan and publish a Craft job for <paramref name="count"/> of the prefab, delivered to
        /// <paramref name="player"/>; false with the reason in words (no recipe, lacks, reserved, no fabricator). On success
        /// <paramref name="why"/> is "" or says that it uses what a life-critical target keeps (the player wins, §1.3).
        /// </summary>
        public static bool TryCraftFor(Character player, ItemPrefab prefab, int count, out string why) => Order(player, prefab, count, out why);

        /// <summary>The closable gaps on the sub: below target, not stuck, and something is under way or can be started (the backlog's "補庫存").</summary>
        internal static int Closable => rows.Count(r => r.Target.Side == HomeSide.Sub && r.Gap.Missing > 0 && !r.Gap.Stuck && r.Why == null);

        /// <summary>The live stock, draw and craft jobs (LogisticsDomain's Respond).</summary>
        internal static int LiveJobs => jobs.Count;

        /// <summary>Round start: forgets the counts, the jobs and the orders; registers the backlog sources (SPEC §3.4).</summary>
        private static void Reset()
        {
            rows.Clear();
            states.Clear();
            jobs.Clear();
            skip.Clear();
            lifeReserve.Clear();
            seaMade.Clear();
            orders.Clear();
            spentRods.Clear();
            nextStep = nextCount = nextPlan = 0;
            refusedAt = double.NegativeInfinity;
            craftPass = null;
            DeconBins.Reset();
            HomeBacklog.Register("補庫存", () => Closable);
            HomeBacklog.Register("拆解箱", () => DeconBins.Waiting);
        }

        /// <summary>
        /// Once a second (the module ticks per bot): the jobs under way are followed; every 5 s the stocks are counted at home;
        /// every 5 s, docked with the loop on, new jobs are offered in the D5 order (move, draw, craft) and the decon bins'.
        /// </summary>
        private static void Step()
        {
            if (!Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            double now = GameClock.Now;
            if (!Cadence.Due(ref nextStep, now, StepEvery)) { return; }
            Follow(now);
            if (now >= nextCount)
            {
                nextCount = now + CountEvery;
                Count(now);
            }
            if (!Cadence.Due(ref nextPlan, now, PlanEvery)) { return; }
            bool docked = HomeLoop.Mode == HomeMode.Docked;
            if (docked)
            {
                if (Fixes.HomeStock.On) { PublishMoves(now); }
                if (Fixes.HomeCraft.On)
                {
                    PublishCrafts(now);
                    PublishOrders(now);
                }
                DeconBins.Publish(now);
            }
            Explain(docked, now);
        }

        /// <summary>Game seconds the board last refused a job of ours (HomeJobs.Publish false).</summary>
        private static ref double refusedAt => ref Mine.refusedAt;

        /// <summary>
        /// Why each open sub gap has nothing under way (null: a job of it is open or held, or a run makes it now), for the
        /// backlog (Closable) and monitor I6; a wait (a machine or item in use, the board not taking work) is no fault.
        /// </summary>
        private static void Explain(bool docked, double now)
        {
            foreach (var row in rows)
            {
                if (row.Target.Side != HomeSide.Sub || row.Gap.Missing == 0 || row.Gap.Stuck || row.Making > 0 || jobs.Values.Any(j => j.TargetKey == row.Target.Key))
                {
                    row.Why = null;
                    row.Wait = false;
                    continue;
                }
                if (!docked || now - refusedAt < PlanEvery * 2)
                {
                    row.Why = docked ? "工作板現在不收家裡的工作" : "不在停靠工作的狀態";
                    row.Wait = true;
                    continue;
                }
                if (row.Why != null) { continue; }
                row.Wait = row.Loose.Count > 0 || row.Gap.Drawable > 0 || !Fixes.HomeCraft.On;
                row.Why = row.Loose.Count > 0 ? "散落的都有人拿著、被保留或剛失敗過" : row.Gap.Drawable > 0 ? "哨站的備品都有人拿著或剛失敗過"
                    : !Fixes.HomeCraft.On ? "自動製作關著" : "能做卻沒有排到製作";
            }
        }

        /// <summary>One line "[CWP 庫存] …" to the console and the journal.</summary>
        private static void Note(string text) => Journal.Note(Tag, text);

        /// <summary>A prefab's name for the lines (its identifier when unknown).</summary>
        internal static string Name(Identifier id) => ItemPrefab.Prefabs.TryGet(id, out var prefab) ? prefab.Name.Value : id.Value;
    }
}
