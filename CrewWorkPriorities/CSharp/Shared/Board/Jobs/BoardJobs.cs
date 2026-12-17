// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §3.4). Owner after fan-out: K4 (the adapter and its pilot: the ammo keeper and the
// recharge). Board layer: names no feature. The BoardJob shape is frozen after C0 (fields may be added at the end).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One feature job on the board (2.22.2 §3.4): the offer (kind Job, Sub = the ErrandSource), how each bot appraises it (a
    /// bundle: to the pickup, then to the site), how a grant is carried out, whether it is still wanted, and its end.
    /// </summary>
    internal sealed class BoardJob
    {
        /// <summary>The offer (key kind Job, Target the entity, Sub the ErrandSource).</summary>
        public WorkOffer Offer;
        /// <summary>One bot's appraisal (the pickup chosen per bot, APPROX A9).</summary>
        public Func<Character, WorkOffer, Appraisal> Appraise;
        /// <summary>How a grant is carried out (vanilla objective first).</summary>
        public Func<BoardLease, Actuation> Act;
        /// <summary>Still wanted (false: withdrawn).</summary>
        public Func<bool> Wanted;
        /// <summary>The lease ended.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;
    }

    /// <summary>The generic job adapter (2.22.2 §3.4): features publish BoardJobs; the board solves them; the actuator runs them. C0 stubs.</summary>
    internal static class BoardJobs
    {
        /// <summary>Publishes (or republishes) a job while it is wanted; false: not published. C0 stub: never (the owners pick as on the base).</summary>
        public static bool Publish(BoardJob job) => false;

        /// <summary>The Job kind's spec (Board-solved, appraised and acted per job). C0 stub: the default spec.</summary>
        public static KindSpec Spec() => new KindSpec(WorkKind.Job);
    }
}
