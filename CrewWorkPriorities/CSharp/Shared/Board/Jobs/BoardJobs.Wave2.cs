// 2.22.7 K2 (SPEC-2.22.7 §3.7, §3.8, §11). The common parts of the wave-2 chores, so each feature keeps only its eligibility
// and its own end: the offer (kind Job, Sub the ErrandSource, Layer Rest with the feature's old band as its points, 0 lives:
// A-7.5), the appraisal (the walk on the chart, the route's risk within the class's cap), the actuation (the trip table's
// Add, refused by the no-silent-replace rule: nothing to do now; the trip's recorded priority stands for leased and legacy
// runs alike) and a per-target job cache, so a republish allocates nothing (§11: no allocation in the publishers' seconds).
// The end cause of a run whose trip was taken off the list (pruned, preempted, replaced, timed out) is the trip's ending
// mapped by EndCauses.Of (§3.8), not the actuator's generic "removed" Failed, and the failure memory is told the same.
// Board layer: names no feature.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the wave-2 chores' common offer, appraisal, actuation and job cache.</summary>
    internal static partial class BoardJobs
    {
        /// <summary>
        /// A wave-2 chore's offer: kind Job on <paramref name="target"/> (an entity id) for <paramref name="source"/> (the
        /// ErrandSource), Layer Rest with <paramref name="points"/> (the feature's old band) and <paramref name="prevented"/>
        /// expected lives (the ledger's, where a stock row exists), the class's value, pinned to <paramref name="pinnedTo"/> (an
        /// entity id; 0: open). <paramref name="ship"/>: a Ship offer with those lives (a refill closing a Life-critical gap).
        /// No allocation.
        /// </summary>
        internal static WorkOffer ChoreOffer(int target, int source, string label, string module, float points, WorkClass cls, Hull site,
            int pinnedTo = 0, WorkNeeds needs = WorkNeeds.None, float prevented = 0f, bool ship = false) =>
            new WorkOffer(new WorkKey(WorkKind.Job, target, source), label, module, LeaseRules.ClassValue(ship ? WorkClass.Ship : cls), siteHull: site?.ID ?? 0,
                cls: ship ? WorkClass.Ship : cls, needs: needs, pinnedTo: pinnedTo, ttl: 3f,
                stake: ship ? new Stake(Layer.Ship, prevented, 1f, Weights.Default.DefaultWork)
                    : new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, prevented: prevented, points: points));

        /// <summary>
        /// A chore's appraisal for one bot: the walk to <paramref name="site"/> on the chart plus <paramref name="work"/> seconds,
        /// blocked when there is no way or the route's risk is above <paramref name="cls"/>'s cap (Risk.WithinCap). No allocation.
        /// </summary>
        internal static Appraisal ChoreAppraisal(Character bot, Hull site, float work, WorkClass cls, int pickup = 0)
        {
            if (bot == null || site == null) { return Appraisal.Blocked("不在船艙裡"); }
            float seconds = HullChart.Seconds(bot, site, running: false, out bool exact);
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Route(bot, site.ID, work);
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(cls, risk, 0f, Weights.Default, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds + work, exact, risk, parts, 0f, 0f, pickup: pickup);
        }

        /// <summary>
        /// A chore's actuation: <paramref name="objective"/> registered in the trip table with <paramref name="info"/> (its
        /// priority ranks it, Executor.Trips) and run by the actuator; <paramref name="abort"/> the feature's own reason to stop
        /// (a timeout, the peace gone), <paramref name="stopped"/> its cleanup. Null: the trip was refused (another job's
        /// objective of its type kept, §3.8) or there was no bot: the grant is let go, the work stays on the board.
        /// </summary>
        internal static Actuation Carry(Character bot, AIObjective objective, TripInfo info, Func<BoardLease, string> abort = null,
            Action<BoardLease, AIObjective> stopped = null)
        {
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || objective == null || info == null) { return null; }
            if (!Executor.Trips.Add(manager, objective, info)) { return null; }
            NoteCarried(objective);
            // No measure: the actuator's stall watch stays off (Actuator.Stalled); the features time their trips out through abort.
            return new Actuation { Make = (l, m) => objective, Abort = abort, OnStop = stopped };
        }

        /// <summary>
        /// The run was taken away for something else (2.22.6's "interrupted": no penalty, the work stays): outranked, revoked
        /// (the feature's own stop, the board's), an order, a reflex, handed over, ruled out, the bot unfit or never there.
        /// Done, a failure (Failed, Unreachable, Stalled) and Unknown are not.
        /// </summary>
        internal static bool Interrupted(EndCause cause) =>
            cause is EndCause.Outranked or EndCause.Revoked or EndCause.Ordered or EndCause.Reflex or EndCause.Handed or EndCause.Ruled
                or EndCause.Unfit or EndCause.NoShow;

        /// <summary>
        /// The end cause of a run whose objective is a trip the actuator saw leave the list (its generic Failed, or Unknown with
        /// &lt;HandoverFixes endcause&gt; off): the trip's recorded ending mapped by EndCauses.Of (§3.8; pruned, preempted,
        /// replaced: not a failure), and the failure memory told the same (an interruption forgets the Failed hold). Others as given.
        /// </summary>
        private static EndCause Refine(EndCause cause, AIObjective objective, Character bot, WorkKey key, double now, ref string why)
        {
            if (objective == null || cause is not (EndCause.Failed or EndCause.Unknown)) { return cause; }
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (Executor.Trips.EndOf(objective, manager) is not TripEnding ending || ending.End is TripEnd.Running or TripEnd.Abandoned) { return cause; }
            var mapped = EndCauses.Of(ending.End);
            if (mapped == cause) { return cause; }
            why = ending.Describe();
            FailMemory.Note(bot, key, mapped, now, why);
            return mapped;
        }

        /// <summary>
        /// The jobs one wave-2 source has made, by target (an entity id): built once, republished each second with a new offer
        /// (a struct), so a republish allocates nothing. Trimmed (every <see cref="TrimEvery"/> s) of the jobs off the board.
        /// </summary>
        internal sealed class JobCache<T> where T : class
        {
            /// <summary>How often the cache drops the jobs no longer on the board (game seconds).</summary>
            private const double TrimEvery = 30.0;
            /// <summary>The jobs and their feature state by target.</summary>
            private readonly Dictionary<int, (BoardJob Job, T State)> byTarget = new Dictionary<int, (BoardJob, T)>();
            /// <summary>Targets to drop (reused).</summary>
            private readonly List<int> stale = new List<int>();
            /// <summary>When it is trimmed next (Cadence.Due).</summary>
            private double nextTrim;

            /// <summary>The job and state of a target (false: none yet).</summary>
            public bool TryGet(int target, out BoardJob job, out T state)
            {
                if (byTarget.TryGetValue(target, out var e))
                {
                    job = e.Job;
                    state = e.State;
                    return true;
                }
                job = null;
                state = null;
                return false;
            }

            /// <summary>Keeps a new job and its state for a target; returns the job.</summary>
            public BoardJob Add(int target, BoardJob job, T state)
            {
                byTarget[target] = (job, state);
                return job;
            }

            /// <summary>The states kept (read only).</summary>
            public IEnumerable<T> States
            {
                get
                {
                    foreach (var e in byTarget.Values) { yield return e.State; }
                }
            }

            /// <summary>Drops the jobs that are neither on the board nor carried out (at most every 30 s).</summary>
            public void Trim(double now)
            {
                if (!Cadence.Due(ref nextTrim, now, TrimEvery)) { return; }
                stale.Clear();
                foreach (var pair in byTarget)
                {
                    var key = pair.Value.Job.Offer.Key;
                    if (Of(key) != pair.Value.Job && !Busy(key)) { stale.Add(pair.Key); }
                }
                foreach (int t in stale) { byTarget.Remove(t); }
                stale.Clear();
            }

            /// <summary>Forgets everything (round start).</summary>
            public void Clear()
            {
                byTarget.Clear();
                stale.Clear();
                nextTrim = 0.0;
            }
        }
    }
}
