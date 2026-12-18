// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3). Owner after fan-out: K1 (the per-phase Perf.Own slots, the over-budget count
// and its I8 line, the deferral of deferrable phases every 5th cycle). App/Wiring.cs fills the table once (integrator).
using System;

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
        /// <summary>全船領域: DomainHost.Tick, IncidentBook.Tick, ShipMode.Tick.</summary>
        Domains = 4,
        /// <summary>工作板：名冊: WorkBoard.ComputeRoster, BotStates.Tick.</summary>
        Roster = 5,
        /// <summary>工作板：求解: WorkBoard.ComputeSolve, Actuator.Watch.</summary>
        Solve = 6,
        /// <summary>結果監看: Outcomes.Tick (deferrable).</summary>
        Outcomes = 7,
    }

    /// <summary>The phase table: what each phase runs, its ms budget and whether it may be deferred (never Life/Ship work).</summary>
    internal static class Phases
    {
        /// <summary>The number of phases in a second.</summary>
        public const int Count = 8;

        /// <summary>What each phase runs (null: nothing set).</summary>
        private static readonly Action[] runs = new Action[Count];
        /// <summary>Each phase's budget in ms (a factor of &lt;RuntimeFixes phasebudget&gt;: 0.75 for phases 0 and 5, 0.5 for 7).</summary>
        private static readonly float[] budgets = new float[Count];
        /// <summary>Each phase may be deferred when over budget.</summary>
        private static readonly bool[] deferrable = new bool[Count];

        /// <summary>Sets phase <paramref name="p"/>: what it runs, its budget and whether it may be deferred (App/Wiring.cs).</summary>
        public static void Set(Phase p, Action run, float budgetMs, bool deferrable)
        {
            runs[(int)p] = run;
            budgets[(int)p] = budgetMs;
            Phases.deferrable[(int)p] = deferrable;
        }

        /// <summary>What phase <paramref name="p"/> runs (null: not set).</summary>
        internal static Action Run(Phase p) => runs[(int)p];

        /// <summary>Phase <paramref name="p"/>'s budget, ms.</summary>
        internal static float Budget(Phase p) => budgets[(int)p];

        /// <summary>Phase <paramref name="p"/> may be deferred.</summary>
        internal static bool Deferrable(Phase p) => deferrable[(int)p];

        /// <summary>The round's longest run of phase <paramref name="p"/>, ms. C0: 0 (K1).</summary>
        public static float Max(Phase p) => 0f;
    }
}
