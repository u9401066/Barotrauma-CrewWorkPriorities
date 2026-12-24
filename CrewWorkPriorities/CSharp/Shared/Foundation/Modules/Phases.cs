// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3); filled by K1: the per-phase Perf.Own slots, the round's maxima, the over-budget
// streak and its I8 line, the deferral of deferrable phases every 5th cycle. App/Wiring.cs fills the table once (integrator).
// Budgets are set in Wiring at <RuntimeFixes phasebudget> = 2 ms and scaled here by phasebudget / 2 (C0 report §5.8).
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The eight phases of the 1 Hz world chain, at k/8 s within each second (2.22.4 §3.6).</summary>
    internal enum Phase : byte
    {
        /// <summary>物品快照: the sliced ItemScan's buffer swap and MedStock.</summary>
        Items = 0,
        /// <summary>情勢: WorldState's situation.</summary>
        World = 1,
        /// <summary>損管評估: DamageControl.Refresh (with PressureDoors.Update and StarvedTick inside it), SealGuard.Refresh.</summary>
        Damage = 2,
        /// <summary>火警與派工: FireFighting.Refresh, Dispatch.Refresh.</summary>
        FireDispatch = 3,
        /// <summary>全船領域: ShipPicture.Tick, IncidentBook.Tick, ShipMode.Tick.</summary>
        Domains = 4,
        /// <summary>工作板：名冊: WorkBoard.ComputeRoster, BotStates.Tick.</summary>
        Roster = 5,
        /// <summary>工作板：求解: WorkBoard.ComputeSolve, Actuator.Watch.</summary>
        Solve = 6,
        /// <summary>結果監看: Outcomes.Slice (deferrable; the lazy chain calls Outcomes.Tick).</summary>
        Outcomes = 7,
    }

    /// <summary>
    /// The phase table: what each phase runs, its ms budget and whether it may be deferred (never Life/Ship work), and this
    /// round's figures per phase (longest run, runs over budget, the I8 streaks, deferral). Run by <see cref="FrameDriver"/>.
    /// </summary>
    internal static class Phases
    {
        /// <summary>The number of phases in a second.</summary>
        public const int Count = 8;
        /// <summary>Over budget this many cycles in a row: the I8 line, and a deferrable phase is deferred.</summary>
        internal const int StreakLimit = 3;
        /// <summary>A deferred phase runs only every this many cycles until a run is under its budget again.</summary>
        internal const int DeferEvery = 5;
        /// <summary>The budget each Wiring figure was written for (&lt;RuntimeFixes phasebudget&gt;'s default).</summary>
        private const float WiredAt = 2f;

        /// <summary>The phases' names in the lines (zh-TW, §3.6).</summary>
        private static readonly string[] names = { "物品快照", "情勢", "損管評估", "火警與派工", "全船領域", "工作板：名冊", "工作板：求解", "結果監看" };

        /// <summary>What each phase runs (null: nothing set).</summary>
        private static readonly System.Action[] runs = new System.Action[Count];
        /// <summary>2.22.4 review (runtime-3): what a deferred phase still runs on the cycles it skips (null: nothing).</summary>
        private static readonly System.Action[] lights = new System.Action[Count];
        /// <summary>2.22.10 audit (perf-1): a diagnostic run after each run of the phase, outside its timing and budget (null: none).</summary>
        private static readonly System.Action[] afters = new System.Action[Count];
        /// <summary>Each phase's budget in ms at phasebudget 2 (0.75 of it for phases 0 and 5, half for 7: Wiring's figures).</summary>
        private static readonly float[] budgets = new float[Count];
        /// <summary>Each phase may be deferred when over budget.</summary>
        private static readonly bool[] deferrable = new bool[Count];
        /// <summary>Each phase's Perf slot (an own slot: its features count themselves, the phase keeps the rest).</summary>
        private static readonly Perf.Slot[] slots = new Perf.Slot[Count];

        /// <summary>This round's longest run of each phase after Perf's warm-up, ms (the whole run, nested features included).</summary>
        private static readonly float[] max = new float[Count];
        /// <summary>Each phase's runs over its budget in a row (after the warm-up).</summary>
        private static readonly int[] streak = new int[Count];
        /// <summary>This round's runs of each phase over its budget (after the warm-up).</summary>
        private static readonly int[] over = new int[Count];
        /// <summary>The I8 line was printed for the phase this round.</summary>
        private static readonly bool[] said = new bool[Count];
        /// <summary>A deferrable phase is deferred (runs every <see cref="DeferEvery"/>th cycle).</summary>
        private static readonly bool[] deferred = new bool[Count];
        /// <summary>This round's cycles a deferred phase was skipped.</summary>
        private static readonly int[] skipped = new int[Count];
        /// <summary>Game seconds of each phase's last run (NaN: none this round).</summary>
        private static readonly double[] lastRun = NaNs();

        /// <summary>Sets phase <paramref name="p"/>: what it runs, its budget and whether it may be deferred (App/Wiring.cs).</summary>
        public static void Set(Phase p, System.Action run, float budgetMs, bool deferrable)
        {
            runs[(int)p] = run;
            budgets[(int)p] = budgetMs;
            Phases.deferrable[(int)p] = deferrable;
        }

        /// <summary>
        /// 2.22.4 review (runtime-3): what deferrable phase <paramref name="p"/> still runs on a cycle its deferral skips (the
        /// outcome monitors' every-second part: the losses and the clock watch), timed in the phase's slot, not its budget.
        /// </summary>
        public static void SetLight(Phase p, System.Action light) => lights[(int)p] = light;

        /// <summary>
        /// 2.22.10 audit (perf-1): a diagnostic run (the trace's incident log) after every run of phase <paramref name="p"/>,
        /// full or light, measured after the phase's time is taken: never in its budget, its longest run or the I8 streak.
        /// </summary>
        public static void SetAfter(Phase p, System.Action after) => afters[(int)p] = after;

        /// <summary>The diagnostic run after phase <paramref name="p"/> (null: none).</summary>
        internal static System.Action After(Phase p) => afters[(int)p];

        /// <summary>What phase <paramref name="p"/> runs (null: not set).</summary>
        internal static System.Action Run(Phase p) => runs[(int)p];

        /// <summary>What deferred phase <paramref name="p"/> runs on a skipped cycle (null: nothing).</summary>
        internal static System.Action Light(Phase p) => lights[(int)p];

        /// <summary>Phase <paramref name="p"/>'s budget now, ms: Wiring's figure scaled by &lt;RuntimeFixes phasebudget&gt; / 2.</summary>
        internal static float Budget(Phase p) => budgets[(int)p] * Fixes.PhaseBudget.Value / WiredAt;

        /// <summary>Phase <paramref name="p"/> may be deferred.</summary>
        internal static bool Deferrable(Phase p) => deferrable[(int)p];

        /// <summary>The round's longest run of phase <paramref name="p"/> after the warm-up, ms.</summary>
        public static float Max(Phase p) => max[(int)p];

        /// <summary>Phase <paramref name="p"/>'s name in the lines ("工作板：求解").</summary>
        internal static string Name(Phase p) => names[(int)p];

        /// <summary>Phase <paramref name="p"/>'s Perf slot ("相位 6 工作板：求解"; made on first use).</summary>
        internal static Perf.Slot Slot(Phase p)
        {
            int i = (int)p;
            if (slots[i] == null)
            {
                slots[i] = Perf.Own($"相位 {i} {names[i]}");
                slots[i].Phase = true;
            }
            return slots[i];
        }

        /// <summary>Game seconds of phase <paramref name="p"/>'s last run (NaN: none this round).</summary>
        internal static double LastRun(Phase p) => lastRun[(int)p];

        /// <summary>Phase <paramref name="p"/> is deferred now (runs every <see cref="DeferEvery"/>th cycle).</summary>
        internal static bool Deferred(Phase p) => deferred[(int)p];

        /// <summary>This round's runs of phase <paramref name="p"/> over its budget.</summary>
        internal static int Over(Phase p) => over[(int)p];

        /// <summary>The phase is deferred now and <paramref name="cycle"/> is not one it runs in (every <see cref="DeferEvery"/>th).</summary>
        internal static bool Skips(Phase p, long cycle)
        {
            int i = (int)p;
            if (!deferred[i] || cycle % DeferEvery == 0) { return false; }
            skipped[i]++;
            return true;
        }

        /// <summary>
        /// A run of phase <paramref name="p"/> took <paramref name="ms"/> at <paramref name="now"/>: its maximum, and after the
        /// warm-up its budget streak. Three runs over budget in a row print the I8 line once a round; a deferrable phase is
        /// then deferred until a run is under budget again. Life/Ship phases are never deferred (§3.6, design §3.8).
        /// </summary>
        internal static void Ran(Phase p, double ms, double now, bool warm)
        {
            int i = (int)p;
            lastRun[i] = now;
            if (!warm) { return; }
            if (ms > max[i]) { max[i] = (float)ms; }
            float budget = Budget(p);
            if (ms <= budget)
            {
                streak[i] = 0;
                deferred[i] = false;
                return;
            }
            over[i]++;
            if (++streak[i] < StreakLimit) { return; }
            if (deferrable[i]) { deferred[i] = true; }
            if (said[i]) { return; }
            said[i] = true;
            string defer = deferrable[i] ? $"，之後每 {DeferEvery} 秒跑一次直到回到預算內" : "（攸關人命或船，不延後）";
            // 2.26.0: a detail: nobody in the round can act on it, and the [CWP 量測] table and the RESULT line carry the phases' figures.
            Log.Detail(LogArea.Report, $"[CWP 效能] 相位「{names[i]}」連續 {StreakLimit} 秒超過預算（{budget:0.0} 毫秒；這次 {ms:0.0}）{defer}");
        }

        /// <summary>The slowest phase this round (its name and ms; "" and 0 when none ran after the warm-up).</summary>
        internal static (string Name, float Ms) Slowest()
        {
            int best = -1;
            for (int i = 0; i < Count; i++)
            {
                if (max[i] > 0f && (best < 0 || max[i] > max[best])) { best = i; }
            }
            return best < 0 ? ("", 0f) : (names[best], max[best]);
        }

        /// <summary>This round's runs over budget, all phases.</summary>
        internal static int OverTotal()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) { n += over[i]; }
            return n;
        }

        /// <summary>This round's skipped runs of deferred phases, all phases.</summary>
        internal static int SkippedTotal()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) { n += skipped[i]; }
            return n;
        }

        /// <summary>Round start: the figures again from zero (the table stays).</summary>
        internal static void Reset()
        {
            for (int i = 0; i < Count; i++)
            {
                max[i] = 0f;
                streak[i] = over[i] = skipped[i] = 0;
                said[i] = deferred[i] = false;
                lastRun[i] = double.NaN;
            }
        }

        /// <summary>One NaN per phase.</summary>
        private static double[] NaNs()
        {
            var a = new double[Count];
            for (int i = 0; i < Count; i++) { a[i] = double.NaN; }
            return a;
        }
    }
}
