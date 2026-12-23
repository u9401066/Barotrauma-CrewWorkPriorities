// contract 2.22.7 C0 (SPEC-2.22.7 §3.7 "Legacy path", D-7.2, §4.2); body K2. <BoardFixes jobswave2="false">: a wave-2 feature's
// old pick (who goes) is run through Legacy: the job's own actuation (BoardJob.ActFor) is started un-leased (Actuator.Run, the
// job's group and label, no fixed priority: the trip table's priority stands) and its end comes back through BoardJob.Closed
// with the run's EndCause, so a job's lifecycle is the same in both modes and only the pick differs. The ends of the legacy
// runs are read from Actuator.Runs at the next second (a stopped run stays listed until the watch after BoardJobs.Tick), and
// noted in the failure memory as a lease's end would be (Actuator.Ended). Board layer: names no feature.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.7 (§3.7): &lt;BoardFixes jobswave2="false"&gt;: a wave-2 feature's old pick (who goes) is kept as a function and run
    /// through this one adapter, so the job's lifecycle (Act, Wanted, Closed) is the same in both modes and only the pick differs.
    /// </summary>
    internal static partial class BoardJobs
    {
        /// <summary>One legacy run under way.</summary>
        private sealed class LegacyRun
        {
            /// <summary>The job.</summary>
            public BoardJob Job;
            /// <summary>The picked bot.</summary>
            public Character Bot;
            /// <summary>The run's objective.</summary>
            public AIObjective Objective;
        }

        /// <summary>The legacy runs under way.</summary>
        private static List<LegacyRun> legacyRuns => Mine.legacyRuns;
        /// <summary>The priority of a legacy run: none of its own (NaN), the trip table's or vanilla's stands (Actuator.FixedPriority).</summary>
        private static readonly Func<float> NoFixedPriority = () => float.NaN;
        /// <summary>&lt;BoardFixes jobswave2&gt; as read at round start (null: not read yet this round).</summary>
        private static ref bool? wave2Switch => ref Mine.wave2Switch;

        /// <summary>
        /// 2.22.7 review (jobs-3): the errand claim of a legacy run (App/Wiring sets it to RosterSweep.Claim, a layer above): the
        /// bot, the job, the run's objective, what its lapse does (the run stopped). Null: no claim (the 2.22.7 merge's behaviour).
        /// </summary>
        // R36 kept jobswave2 2.23
        internal static Action<Character, BoardJob, AIObjective, Action> LegacyClaim;

        /// <summary>Legacy picks this round that started a run (self-check 雜務 (a): 0 with jobswave2 on).</summary>
        internal static int LegacyRuns { get => Mine.LegacyRuns; private set => Mine.LegacyRuns = value; }

        /// <summary>&lt;BoardFixes jobswave2&gt; as read at round start (D-7.13: a change applies next round).</summary>
        internal static bool Wave2Switch => wave2Switch ??= Fixes.BoardJobsWave2.On;

        /// <summary>
        /// The wave-2 sources publish (the board picks who goes): &lt;BoardFixes jobswave2&gt; and the adapter on. False: each
        /// wave-2 feature runs its old pick through <see cref="Legacy"/>.
        /// </summary>
        internal static bool Wave2 => On && Wave2Switch;

        /// <summary>
        /// 2.22.9 review (removal-1, D1-a): a wave-2 feature's old pick may run: only with &lt;BoardFixes jobswave2&gt; itself off
        /// (the kept Tier B path, 2.22.10 decides). With the switch on and the board's Job kind not on (mode off or shadow, not
        /// listed, or isolated for the round) nothing is published and nothing is picked: vanilla does that work.
        /// </summary>
        internal static bool OldPicks => !Wave2Switch;

        /// <summary>
        /// 2.22.9 recheck 2 (r2a-2): a wave-2 feature's own old pick that started a run outside <see cref="Legacy"/> (K4's
        /// chores), counted with <see cref="LegacyRuns"/> so self-check 雜務 (a) sees it.
        /// </summary>
        internal static void CountOldRun() => LegacyRuns++;

        /// <summary>
        /// The old pick for <paramref name="job"/>: <paramref name="pick"/> names the bot (null: nobody now); the adapter runs the
        /// job's actuation for it un-leased (Actuator.Run, the job's group and label) and reports its end through
        /// <see cref="BoardJob.Closed"/>. True: a run started. False: nothing ran (no bot, the job's key already runs, or the
        /// actuation gave nothing).
        /// </summary>
        public static bool Legacy(BoardJob job, Func<Character> pick)
        {
            if (job == null || pick == null || job.ActFor == null) { return false; }
            // 2.22.9 review (removal-1): no CWP pick when the switch is on (the board off or isolated hands the work to vanilla).
            if (!OldPicks) { return false; }
            var bot = pick();
            if (bot == null || bot.IsPlayer || bot.Removed || bot.IsDead) { return false; }
            var key = job.Offer.Key;
            // 2.22.7 review (jobs-12): no failure-memory hold here: the old picks retried on their own next scan in 2.22.6 (the
            // switch off is 2.22.6); the memory still notes the ends (SweepLegacy) for the board's own grants.
            if (Busy(key)) { return false; }
            if (job.Wanted != null && !job.Wanted()) { return false; }
            if (Suspended(job.Offer) != null) { return false; }
            var act = job.ActFor(bot);
            if (act == null) { return false; }
            var objective = Actuator.Run(bot, act, job.Priority ?? NoFixedPriority, job.Group.Length > 0 ? job.Group : WorkKinds.Label(WorkKind.Job), job.Offer.Label);
            if (objective == null) { return false; }
            legacyRuns.Add(new LegacyRun { Job = job, Bot = bot, Objective = objective });
            LegacyRuns++;
            // 2.22.7 review (jobs-3): the 2.22.6 errand claim for the owners that had one (the roster sees the bot busy; a lapse
            // for the class's limit stops the run, as the old lapse closed it). 2.22.7 recheck 2 (r2a-5): the owner's own 2.22.6
            // lapse when it has one (BoardJob.LegacyLapse), else the run stopped as the owner's timeout (Stalled, not Handed).
            // R36 kept jobswave2 2.23
            if (job.ClaimWhenLegacy && LegacyClaim != null)
            {
                var own = job.LegacyLapse;
                Action lapse = () => Actuator.Cancel(objective, stopHands: true, "差事逾時", EndCause.Stalled);
                if (own != null) { lapse = () => own(bot); }
                LegacyClaim(bot, job, objective, lapse); // R36 kept jobswave2 2.23
            }
            NoteGranted(job, bot);
            return true;
        }

        /// <summary>
        /// Once a second (Tick, before the sources): each legacy run the actuator stopped (or no longer lists) ends: the failure
        /// memory notes it as a lease's end would be, the job's Closed gets the cause.
        /// </summary>
        private static void SweepLegacy(double now)
        {
            for (int i = legacyRuns.Count - 1; i >= 0; i--)
            {
                var r = legacyRuns[i];
                var run = RunOf(r.Objective);
                if (run != null && !run.Stopped) { continue; }
                legacyRuns.RemoveAt(i);
                var cause = run?.Cause ?? EndCause.Unknown;
                string why = EndCauses.Words(cause);
                FailMemory.Note(r.Bot, r.Job.Offer.Key, cause, now, why);
                cause = Refine(cause, r.Objective, r.Bot, r.Job.Offer.Key, now, ref why);
                NoteEnd(r.Job, cause, why);
                try { r.Job.Closed?.Invoke(r.Bot, cause, why); }
                catch (Exception e) { Log.Problem(LogArea.Board, $"[CWP 雜務] {r.Job.Offer.Label} 的結束處理出錯（{e.Message}）"); }
            }
        }

        /// <summary>The actuator's run of an objective (null: none listed).</summary>
        private static Actuator.ActRun RunOf(AIObjective objective)
        {
            var runs = Actuator.Runs;
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i].Objective == objective) { return runs[i]; }
            }
            return null;
        }

        /// <summary>The bot carrying out the job on <paramref name="key"/> now, leased or legacy (null: nobody).</summary>
        internal static Character Holder(WorkKey key)
        {
            foreach (var lease in leased.Keys)
            {
                if (lease.Live && lease.Key.Equals(key)) { return lease.Bot; }
            }
            foreach (var r in legacyRuns)
            {
                if (r.Job.Offer.Key.Equals(key)) { return r.Bot; }
            }
            return null;
        }

        /// <summary>Someone carries out the job on <paramref name="key"/> now (a live lease or a legacy run).</summary>
        internal static bool Busy(WorkKey key) => Holder(key) != null;

        /// <summary>The runs of one source (ErrandSource as int) under way now, leased or legacy (FloorSweep's few sweepers).</summary>
        internal static int Running(int source)
        {
            int n = 0;
            foreach (var lease in leased.Keys)
            {
                if (lease.Live && lease.Key.Sub == source) { n++; }
            }
            foreach (var r in legacyRuns)
            {
                if (r.Job.Offer.Key.Sub == source) { n++; }
            }
            return n;
        }

        /// <summary>The job of one source <paramref name="bot"/> carries out now (null: none).</summary>
        internal static BoardJob RunningFor(Character bot, int source)
        {
            if (bot == null) { return null; }
            foreach (var pair in leased)
            {
                if (pair.Key.Live && pair.Key.Bot == bot && pair.Key.Key.Sub == source) { return pair.Value; }
            }
            foreach (var r in legacyRuns)
            {
                if (r.Bot == bot && r.Job.Offer.Key.Sub == source) { return r.Job; }
            }
            return null;
        }

        /// <summary>Self-check 雜務 (b): a pinned job held by another bot than its pin, in words (null: none). Allocates only on failure.</summary>
        internal static string PinBroken()
        {
            foreach (var pair in leased)
            {
                int pin = pair.Value.Offer.PinnedTo;
                if (pin != 0 && pair.Key.Live && pair.Key.Bot != null && pair.Key.Bot.ID != pin) { return $"{pair.Value.Offer.Label}：{pair.Key.Bot.Name}"; }
            }
            foreach (var r in legacyRuns)
            {
                int pin = r.Job.Offer.PinnedTo;
                if (pin != 0 && r.Bot.ID != pin) { return $"{r.Job.Offer.Label}：{r.Bot.Name}"; }
            }
            return null;
        }

        /// <summary>Round start: the legacy runs and counter start again, the switch is read again (called from Reset).</summary>
        internal static void ResetLegacy()
        {
            LegacyRuns = 0;
            legacyRuns.Clear();
            wave2Switch = null;
            ResetChores();
            ResetSelfCheck();
        }
    }
}
