// target: CrewWorkPriorities/CSharp/Shared/Board/Execution/KindSpec.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP2 core-runtime (the class); each kind's spec is built by its
// feature (App/BoardKinds.cs connects them). Every callback may be left null: the default then applies.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Who decides who takes a kind's tasks.</summary>
    internal enum KindSolver
    {
        /// <summary>Its feature's own solver (the gunnery planner, the caregiver order) asks <see cref="Leases.Request"/>.</summary>
        Owner,
        /// <summary>The board's clearing house, once a second, from the bots' bids; the feature only publishes and executes.</summary>
        Board,
    }

    /// <summary>
    /// How one kind of work is done (the executor's registration, DESIGN I): who solves it, the priority its leased
    /// objective gets (2.21.0 keeps each kind's 2.20.7 number), how presence is seen, and what to do on grant, park,
    /// resume, end and relief. A feature builds its kinds' specs; App/BoardKinds.cs hands them to <see cref="Executor.Define"/>.
    /// </summary>
    internal sealed class KindSpec
    {
        /// <summary>The kind.</summary>
        public readonly WorkKind Kind;
        /// <summary>Who solves it.</summary>
        public KindSolver Solver = KindSolver.Owner;
        /// <summary>Seconds without presence before its leases are parked (NaN: the class's).</summary>
        public float ParkAfter = float.NaN;
        /// <summary>Seconds parked before they expire (NaN: the class's).</summary>
        public float ExpireAfter = float.NaN;
        /// <summary>
        /// The priority of a leased objective: (lease, objective, the value the 2.20.7 rules gave) → value below 60. Null: the
        /// ruled value unchanged (2.21.0's station and medical kinds). A band that raises (Fuel, Cover, the CPR runner) leaves
        /// a value Casualty defers alone.
        /// </summary>
        public Func<BoardLease, AIObjective, float, float> Band;
        /// <summary>A parked lease's objective waits at <see cref="Executor.ParkedCap"/> (false for Treat: the bot's one RescueAll also serves itself and the safety net).</summary>
        public bool ParkCap = true;
        /// <summary>
        /// The leased objective also does other work (Treat: the bot's one RescueAll treats itself and every other patient),
        /// so its being current isn't the lease's work: a lease parked for absence comes back only when <see cref="Present"/>
        /// says so, and otherwise expires and passes on.
        /// </summary>
        public bool SharedObjective;
        /// <summary>
        /// Presence beyond the objective being alive (e.g. walking toward the turret). Null: <see cref="Executor.Alive"/>.
        /// While a lease is parked its presence is only "the objective is alive" (a parked objective can't be current).
        /// </summary>
        public Func<BoardLease, bool> Present;
        /// <summary>Board-solved: the free test for a bot and an offer. Null: <see cref="FreeNeed.For"/>.</summary>
        public Func<WorkOffer, FreeNeed> NeedOf;
        /// <summary>Board-solved: a bot's neutral cost in seconds (walk plus work; +infinity infeasible). Null: the chart's walk to the site.</summary>
        public Func<Character, WorkOffer, float> Cost;
        /// <summary>A tether kind: the walk (seconds) its tether allows now (&lt;ReactorFuel leash&gt;), for admission. Null: LeaseRules.DefaultLeash.</summary>
        public Func<float> Leash;
        /// <summary>
        /// Granted: create or retarget the objective and bind it (<see cref="Executor.Bind"/>). Every callback below runs at a
        /// safe point (WorkBoard.Apply, from the holder's SortObjectives prefix), never inside vanilla's target loops, and never
        /// calls SortObjectives: to re-rank now it sets the holder's HumanAIController.SortTimer to 0.
        /// </summary>
        public Action<BoardLease> OnGrant;
        /// <summary>Parked, with the reason.</summary>
        public Action<BoardLease, string> OnPark;
        /// <summary>Resumed.</summary>
        public Action<BoardLease> OnResume;
        /// <summary>Ended, with how and why (remove or release the objective; the 2.20.7 fallback for a lease that couldn't be held).</summary>
        public Action<BoardLease, LeaseEnd, string> OnEnd;
        /// <summary>A relief was granted to the second bot for this lease (make before break; the owner flips when it arrives).</summary>
        public Action<BoardLease, Character> OnRelief;

        /// <summary>
        /// 2.21.1: the spec holds only while this says so, read at use time (the claims' spec, &lt;HandoverFixes claimspecs&gt;);
        /// otherwise <see cref="Executor.Spec"/> answers the kind's default spec. Null: always.
        /// </summary>
        public Func<bool> When;

        /// <summary>
        /// 2.22.2 (C0, ADDENDUM §4.6): one bot's appraisal of one offer of this kind (its arrival, risk, absence, stock, a bundle's
        /// pickup). Null: the board's shared model (the Cost or the path cache to the site, the hazard map, the stake's stock).
        /// Read by K2's solve; set by the kinds' owners (K4 Dispatch.Appraise and BoardJobs, K3 Boarding and Extract).
        /// </summary>
        public Func<Character, WorkOffer, Appraisal> Appraise;
        /// <summary>
        /// 2.22.2 (C0, SPEC §2.7): how a granted lease of this kind is executed by a vanilla objective first (the actuator, K4).
        /// Null, or null returned: the kind's own <see cref="OnGrant"/> path, unchanged.
        /// </summary>
        public Func<BoardLease, Actuation> Act;
        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.10, §4.2): the budget a grant of this offer counts against (GrantBudget.Trim, the clearing
        /// house's post-pass, live from K1). Null, or <see cref="GrantBudget.NoBudget"/>: none. K3 sets WaterFromAboard.
        /// </summary>
        public Func<WorkKey, GrantBudget> Budget;

        /// <summary>A spec with every default.</summary>
        public KindSpec(WorkKind kind) { Kind = kind; }
    }
}
