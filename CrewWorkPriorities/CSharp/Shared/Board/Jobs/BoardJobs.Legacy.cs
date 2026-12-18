// contract 2.22.7 C0 (SPEC-2.22.7 §3.7 "Legacy path", D-7.2, §4.2). Owner after fan-out: K2 (the body: the pick granted through
// Actuator.Run, un-leased, the job's Closed fed with the run's EndCause, the counter for self-check 雜務 (a)). Until K2 merges
// it runs nothing and every caller keeps its own 2.22.6 path. Board layer: names no feature.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.7 (§3.7): &lt;BoardFixes jobswave2="false"&gt;: a wave-2 feature's old pick (who goes) is kept as a function and run
    /// through this one adapter, so the job's lifecycle (Act, Wanted, Closed) is the same in both modes and only the pick differs.
    /// </summary>
    internal static partial class BoardJobs
    {
        /// <summary>Legacy picks this round that started a run (self-check 雜務 (a): 0 with jobswave2 on).</summary>
        internal static int LegacyRuns { get; private set; }

        /// <summary>
        /// The old pick for <paramref name="job"/>: <paramref name="pick"/> names the bot (null: nobody now); the adapter runs the
        /// job's actuation for it un-leased (Actuator.Run, the job's group and label) and reports its end through
        /// <see cref="BoardJob.Closed"/>. True: a run started. False: nothing ran (C0: always; the caller's own path runs).
        /// </summary>
        public static bool Legacy(BoardJob job, Func<Character> pick)
        {
            if (job == null || pick == null) { return false; }
            return false;
        }

        /// <summary>Round start: the legacy counter starts again (called from Reset).</summary>
        internal static void ResetLegacy() => LegacyRuns = 0;
    }
}
