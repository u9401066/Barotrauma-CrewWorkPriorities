// contract 2.22.2 C0 (SPEC-2.22.2.md §2.7). Frozen after C0; K4's Actuator runs it, the kinds' owners build it (K4 Dispatch,
// BoardJobs; K3 Boarding, Extract). Board layer: names no feature.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How one granted lease is carried out by an objective, vanilla's first (SPEC-2.22.2 §2.7): the crew-list label, the
    /// objective to build, the progress measure and when it stalls, extra done and abort rules, and the cleanup. Returned by
    /// a kind's <see cref="KindSpec.Act"/>; run by the actuator (K4).
    /// </summary>
    internal sealed class Actuation
    {
        /// <summary>The crew-list label: a vanilla order id or a hidden CWP order id (Orders.xml: cwpcarry, cwpdoor, cwpstandby, cwpretreat).</summary>
        public Identifier Label;
        /// <summary>The label's option (empty: none).</summary>
        public Identifier Option;
        /// <summary>Builds the executing objective (vanilla first); null: not now.</summary>
        public Func<BoardLease, AIObjectiveManager, AIObjective> Make;
        /// <summary>The way there leads out of the ship and back: the walk to the site says nothing, so the arrival watchdog leaves it alone (its objective has a time limit of its own).</summary>
        public bool GoesOut;
        /// <summary>Progress, higher = more done (a gap's opening negated, an item's condition, minus a fire's size); null: arrival only.</summary>
        public Func<BoardLease, float> Measure;
        /// <summary>Seconds on site without <see cref="Measure"/> improving by <see cref="MinStep"/> before the lease ends as stalled.</summary>
        public float StallAfter = 30f;
        /// <summary>The least improvement that counts as progress.</summary>
        public float MinStep = 0.5f;
        /// <summary>Done beyond the objective's own completion (triage at 30 % and above); null: the objective decides.</summary>
        public Func<BoardLease, bool> Done;
        /// <summary>A reason to end it now (revoked): the same rule the feature's own loop filter uses; null result: go on.</summary>
        public Func<BoardLease, string> Abort;
        /// <summary>
        /// 2.22.7 recheck 3 (r3a-2): asked right after <see cref="Abort"/> gave a reason: true when that reason is the feature's
        /// own time limit run out while the bot worked at it (a failure: the trip is recorded as timed out); null or false: the
        /// bot was called away (peace over, a recall), recorded as preempted with no penalty for its mind.
        /// </summary>
        public Func<BoardLease, bool> AbortTimedOut;
        /// <summary>Cleanup when it stops (a repair tool's StopRepairing).</summary>
        public Action<BoardLease, AIObjective> OnStop;
    }
}
