// contract 2.22.8 C0 (SPEC-2.22.8 §3.1, §4.3); body K1. FireTeam on the work board: App/Wiring calls Publish once a second
// in the board phase (its own try and perf slot); App/BoardKinds defines BoardSpec after the 2.21.1 claim spec, so it is asked
// first and holds while BoardDecides does (K1: <BoardFixes fireboard>). C0: BoardDecides is false, nothing is published,
// and the 2.20.7 team (RefreshTeam, SyncLeases, its ClaimBook) runs as in 2.22.7.
using Barotrauma;
using Barotrauma.Items.Components;

namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K1): the fire team on the work board (one key per hand of a burning hull, HandShare's halving).</summary>
    internal static partial class FireFighting
    {
        /// <summary>
        /// The board grants the fire team (K1: &lt;BoardFixes fireboard&gt; on and the kind's spec board-solved). C0: false, the
        /// 2.20.7 team picks its members.
        /// </summary>
        internal static bool BoardDecides => false;

        /// <summary>The board-solved FireTeam spec (K1 fills NeedOf, Cost, Present, Band and the ends); in force while <see cref="BoardDecides"/>.</summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.FireTeam)
        {
            Solver = KindSolver.Board,
            SharedObjective = true,
            ParkCap = false,
            When = () => BoardDecides,
            Appraise = Appraise,
            Act = Act,
        };

        /// <summary>
        /// Publishes this second's FireTeam offers: per burning known home hull with a live Fire run, k keys (HandShare per
        /// slot), lives from FireStake (hot path: no LINQ, no allocation). C0 stub: nothing.
        /// </summary>
        internal static void Publish(double now)
        {
        }

        /// <summary>One bot's appraisal of one FireTeam key (FireSafety's verdicts, the extinguisher, foam as the second method). C0 stub: blocked.</summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer) => Appraisal.Blocked("工作板還沒接手滅火隊");

        /// <summary>The grant's actuation (AIObjectiveFireTeam or the foam grenade). C0 stub: none.</summary>
        internal static Actuation Act(BoardLease lease) => null;

        /// <summary>
        /// A FireTeam hand's way into its fire passes this door (DoorControl.Fire, K2, never shuts it on the team). C0 stub:
        /// false (the 2.22.7 door rules read the team themselves).
        /// </summary>
        internal static bool TeamPathThrough(Door door) => false;
    }
}
