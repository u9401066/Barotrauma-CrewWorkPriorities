// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): the shared pieces of K4's wave-2 board jobs (Refuel, Recharge, Extinguishers,
// TurretAmmo, the ammo keeper's last claim, Sidearm, Quartermaster, HuskCure). Each feature keeps its eligibility (what is
// due, where, how) and its executing objective; the board picks who goes and when. The pattern is MedicalCrafting.Board's
// (2.22.6): the grant runs the feature's old start for the granted bot without its errand claim, and the lease watches the
// objective that start added (Bound). With <BoardFixes jobswave2> off every feature runs its 2.22.6 pick and claim (tagged
// "// R36 kept jobswave2 2.22.10"); 2.22.9 recheck 2 (r2a-2): with the switch on and the board's jobs not on, neither runs
// (OldPick): vanilla.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): the wave-2 chore jobs' common rules: on or not, the per-source cap, the stakes, the pricing and the bound actuation.</summary>
    internal static class ChoreBoard
    {
        /// <summary>
        /// The wave-2 chores run on the board: &lt;BoardFixes jobswave2&gt; as read at round start (D-7.13: a change applies next
        /// round, as for K2's chores and the executor's guard) and the board's jobs on (not in shadow).
        /// </summary>
        internal static bool On => BoardJobs.Wave2;

        /// <summary>
        /// 2.22.9 recheck 2 (r2a-2, D1-a): a chore's own 2.22.6 pick may run: only with &lt;BoardFixes jobswave2&gt; itself off
        /// (<see cref="BoardJobs.OldPicks"/>). With the switch on and the board's Job kind not on (off, shadow, not listed or
        /// isolated) neither the offer nor the old pick runs: vanilla does that work.
        /// </summary>
        internal static bool OldPick => BoardJobs.OldPicks;

        /// <summary>2.22.9 recheck 2 (r2a-2): a chore's old pick started a run (counted for self-check 雜務 (a)); returns <paramref name="started"/>.</summary>
        internal static bool Ran(bool started)
        {
            if (started) { BoardJobs.CountOldRun(); }
            return started;
        }

        /// <summary>Each source publishes at most this many jobs a second (SPEC-2.22.7 §11; its best first).</summary>
        internal static int Cap => (int)Weights.Default.MaxLivePerSource;

        /// <summary>
        /// A chore's stake (SPEC-2.22.7 §3.7 "points = today's band"): the Rest layer, no lives, its old vanilla priority as
        /// points, so the board orders the chores as the old priority ladder did.
        /// </summary>
        internal static Stake Rest(float points) => new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: points);

        /// <summary>
        /// A life-support chore's stake (Refuel's air with a clock, a husk cure for an infected crewmate): one life at stake
        /// (APPROX, as 2.22.6's explicit medical stakes S=1), the default life weight.
        /// </summary>
        internal static Stake Life() => new Stake(Layer.Life, 1f, Weights.Default.LifeQ, Weights.Default.DefaultWork);

        /// <summary>
        /// A ship-safety chore's stake (a turret's ammunition in a fight, an extinguisher by a fire risk, the armoury in an
        /// alert): the gunnery post's share of everyone aboard (APPROX, Gunnery.PostStake's rule).
        /// </summary>
        internal static Stake Ship() =>
            new Stake(Layer.Ship, System.Math.Max(1, HazardMap.Aboard()) * Weights.Default.PostShareGun, Weights.Default.LifeQ, Weights.Default.DefaultWork);

        /// <summary>
        /// A trip's appraisal (AmmoStock.Board.Priced's rule): the walk to <paramref name="pickup"/> (null: nothing to fetch,
        /// or the bot carries it) and on to <paramref name="site"/>, its route risk (APPROX: both legs from where the bot is),
        /// within the cap of <paramref name="cls"/> when &lt;Risk&gt; is on. <paramref name="pickupId"/>: the item fetched (0: none).
        /// </summary>
        internal static Appraisal Trip(Character bot, Hull pickup, Hull site, WorkClass cls, int pickupId = 0)
        {
            if (bot == null || site == null) { return Appraisal.Blocked("走不到"); }
            float seconds = pickup == null ? HullChart.Seconds(bot, site) : HullChart.Seconds(bot, pickup) + HullChart.Seconds(pickup, site);
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { return Appraisal.Blocked("走不到"); }
            var w = Weights.Default;
            var parts = HazardMap.Route(bot, site.ID, w.DefaultWork);
            if (pickup != null) { parts = Risk.Join(HazardMap.Route(bot, pickup.ID, w.DefaultWork), parts); }
            float risk = Risk.Combine(parts);
            if (!Risk.WithinCap(cls, risk, 0f, w, out string why)) { return Appraisal.Blocked(why ?? "太危險"); }
            return new Appraisal(seconds, false, risk, parts, 0f, 0f, pickup: pickupId);
        }

        /// <summary>
        /// The grant's actuation once the feature's own start has added <paramref name="objective"/> to the bot (the lease
        /// watches it: done when it completes, failed when it is abandoned or gone). <paramref name="stallAfter"/>: the
        /// feature's own time limit (no measure: the feature follows its own progress, as on 2.22.6). 2.22.7 review (jobs-1): none
        /// when the trip table refused the objective (another job's objective of its type kept) or it never reached the bot: the
        /// lease is let go, never the objective added over the kept one.
        /// </summary>
        internal static Actuation Bound(AIObjective objective, float stallAfter) =>
            objective == null || Executor.Trips.WasRefused(objective) ? null : new Actuation { Make = (l, m) => objective, StallAfter = stallAfter };

        /// <summary>
        /// 2.22.7 merge (NOTES-K2 §3): a K4 job's end with its cause. Setting BoardJob.Closed makes the job a wave-2 job: it is
        /// capped with the wave (Weights.Wave2MaxLive), counted under its group in the round line 雜務 and its end refined
        /// (failure memory). The feature's own Ended still does the work.
        /// </summary>
        internal static readonly System.Action<Character, EndCause, string> Counted = (bot, cause, why) => { };

        /// <summary>The bot is a managed, able bot (the board never assigns players; the features' own free tests are the board's now).</summary>
        internal static bool Able(Character bot) =>
            bot != null && !bot.IsPlayer && Config.IsManagedBot(bot) && bot.AIController is HumanAIController && WorldState.IsAble(bot) && !bot.LockHands &&
            bot.CurrentHull != null;
    }
}
