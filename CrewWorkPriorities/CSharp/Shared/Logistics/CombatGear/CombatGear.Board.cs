// 2.22.7 (K3, SPEC-2.22.7 §3.7 BoardJobs wave 2, D-7.16): combat gear trips as pinned board jobs. The feature keeps what is done
// (the planner's pick of armour and bot, the change back's steps, every recheck); only "when" moves to the board: a trip is
// built as before and waits (GearRecord.Pending) until the board grants its pinned job to that bot (its higher work wins
// meanwhile), then it is added as before (Executor.Trips, the gear or return priority) and its state entered. A pending fetch
// keeps StillSafe's limits (逾時, 來不及); a pending change back is dropped after PendingLimit and built again. Off
// (<BoardFixes jobswave2="false">): the job goes through BoardJobs.Legacy (K2's adapter: the same bot, un-leased); while that
// runs nothing, the 2.22.6 errand claim (tagged "// R36 kept jobswave2 2.22.10") stands. Points: the feature's own priority band
// (APPROX A-7.5; Rest layer: the fighter's armour has no ship stake of its own, a labelled approximation of the spec's "Ship in
// Alert": its own Ship and Life work outranks it on the board, as the gear priority stays below every duty band).
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (C0; K3): combat gear trips and restores as wave-2 board jobs.</summary>
    internal static partial class CombatGear
    {
        /// <summary>A built trip waiting for the board's grant.</summary>
        internal sealed class PendingTrip
        {
            /// <summary>The trip (AIObjectiveChangeClothes or the return's AIObjectiveContainItem).</summary>
            public AIObjective Objective;
            /// <summary>Its trip record (added at the grant).</summary>
            public TripInfo Info;
            /// <summary>The job's label.</summary>
            public string Label;
            /// <summary>The lease class (Support for the fetch, Upkeep for the change back and the return).</summary>
            public WorkClass Class;
            /// <summary>The room it happens in (the offer's site).</summary>
            public Hull Site;
            /// <summary>A fetch (needs the bot's trip slot freed, FreeSlot) rather than a change back or a return.</summary>
            public bool Fetch;
            /// <summary>2.22.7 review (jobs-8): the trip's board job, built once (no job and closures per second).</summary>
            public BoardJob Job;
            /// <summary>What the grant starts (the state entered, the notes), with the game seconds.</summary>
            public Action<double> Then;
            /// <summary>When it began waiting.</summary>
            public double Since;
        }

        /// <summary>Seconds a change back or a return waits for the board before it is dropped and built again.</summary>
        private const double PendingLimit = 60.0;
        /// <summary>The board's stall limit of a granted trip (the feature's own rechecks end it sooner).</summary>
        private const float GrantStall = 120f;

        /// <summary>Combat gear trips are board jobs (&lt;BoardFixes jobswave2&gt; and the board jobs on).</summary>
        private static bool OnBoard => BoardJobs.Wave2; // 2.22.7 K3 merge: jobswave2 as read at round start (D-7.13), as K2's chores

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and the feature's own switch): combat gear trips and restores as board jobs, at
        /// most Weights.MaxLivePerSource live.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!OnBoard || records.Count == 0) { return; }
            int live = 0;
            foreach (var r in records.Values)
            {
                if (r.Pending == null) { continue; }
                if (!PendingValid(r, now))
                {
                    r.Pending = null;
                    continue;
                }
                if (live >= Weights.Default.MaxLivePerSource) { break; }
                BoardJobs.Publish(BoardJobs.Pinned(JobOf(r, r.Pending), r.Bot));
                live++;
            }
        }

        /// <summary>
        /// The trip waits for the board (true: board mode, nothing else to do now; the grant starts it), or K2's legacy adapter ran
        /// it (true); false: the caller's 2.22.6 path (the errand claim) runs it. 2.22.9 recheck 2 (r2a-3, D1-a): jobswave2 on
        /// and the board's jobs not on: no CWP trip at all (true): the record ends (IDLE, the armour unmarked and left as it
        /// is), so vanilla's own outfitting decides; never the caller's raw 2.22.6 claim.
        /// </summary>
        private static bool Await(GearRecord r, PendingTrip p, double now)
        {
            p.Since = now;
            r.Pending = p;
            if (OnBoard) { return true; }
            if (!BoardJobs.OldPicks)
            {
                Note(r, $"工作板沒在排雜務：{p.Label} 不自己派人，交給原版", now);
                End(r, GearState.Idle, now);
                return true;
            }
            if (BoardJobs.Legacy(JobOf(r, p), () => r.Bot)) { return true; } // R36 kept jobswave2 2.22.10
            r.Pending = null;
            return false;
        }

        /// <summary>The pending trip still stands: the record live, a fetch still Claimed (StillSafe decides the rest), a change back quiet and in time.</summary>
        private static bool PendingValid(GearRecord r, double now)
        {
            if (r.Bot == null || r.Bot.Removed || r.Bot.IsDead || !records.TryGetValue((r.Bot, r.Slot), out var live) || live != r) { return false; }
            if (r.Pending.Fetch) { return r.State == GearState.Claimed && r.AbortWhy == null; }
            return !Fighting && now - r.Pending.Since < PendingLimit;
        }

        /// <summary>The record's pinned job (kind Job, the armour, ErrandSource.CombatGear), built once per pending trip.</summary>
        private static BoardJob JobOf(GearRecord r, PendingTrip p) => p.Job ??= NewJob(r, p);

        /// <summary>Builds the pending trip's job (its offer, stake and callbacks).</summary>
        private static BoardJob NewJob(GearRecord r, PendingTrip p)
        {
            var key = new WorkKey(WorkKind.Job, r.Armour?.ID ?? 0, (int)Source);
            float band = p.Info.Priority;
            var stake = new Stake(Layer.Rest, 0f, 0f, Weights.Default.DefaultWork, points: band);
            var offer = new WorkOffer(key, p.Label, "CombatGear", band, siteHull: p.Site?.ID ?? 0, cls: p.Class, ttl: 3f, stake: stake);
            return new BoardJob
            {
                Offer = offer,
                Appraise = (bot, o) => Appraise(bot, r, p),
                Act = lease => Act(lease, r, p),
                Wanted = () => r.Pending == p ? PendingValid(r, Timing.TotalTime) : Running(r, p),
                Closed = (bot, cause, why) => Closed(r, p, cause, why),
                Group = "戰備",
            };
        }

        /// <summary>Only the record's own bot (the job is pinned to it): the fetch's walk (as planned), or the work of a change back.</summary>
        private static Appraisal Appraise(Character bot, GearRecord r, PendingTrip p)
        {
            if (bot != r.Bot) { return Appraisal.Blocked("不是這個人的護甲"); }
            float seconds = p.Fetch ? Math.Max(r.Eta, 0f) : Weights.Default.DefaultWork;
            return new Appraisal(seconds, false, 0f, default, 0f, 0f, pickup: r.Armour?.ID ?? 0);
        }

        /// <summary>
        /// The grant (a lease, or K2's legacy adapter with none): the bot's trip slot (a fetch frees it as before; a change back
        /// waits for an empty one), the trip added at its priority, its state entered. Null: nothing now (the pending stays).
        /// </summary>
        private static Actuation Act(BoardLease lease, GearRecord r, PendingTrip p)
        {
            if (r.Pending != p || !PendingValid(r, Timing.TotalTime)) { return null; }
            var bot = lease?.Bot ?? r.Bot;
            var manager = ManagerOf(bot);
            if (bot != r.Bot || manager == null) { return null; }
            if (p.Fetch ? !FreeSlot(bot, manager, out _) : Executor.Trips.Active(manager, out _) != null) { return null; }
            r.Pending = null;
            Executor.Trips.Add(manager, p.Objective, p.Info);
            if (!manager.Objectives.Contains(p.Objective))
            {
                if (p.Fetch) { r.AbortWhy ??= "工作板：加不進去"; }
                return null;
            }
            double now = Timing.TotalTime;
            p.Then(now);
            return new Actuation
            {
                Make = (l, m) => p.Objective,
                Done = l => p.Objective.IsCompleted || (p.Fetch && r.State == GearState.Worn),
                Abort = l => p.Fetch ? r.AbortWhy : null,
                StallAfter = GrantStall,
            };
        }

        /// <summary>The granted trip is still under way (the job stays wanted while it is on the bot's list).</summary>
        private static bool Running(GearRecord r, PendingTrip p) =>
            records.TryGetValue((r.Bot, r.Slot), out var live) && live == r && ManagerOf(r.Bot)?.Objectives.Contains(p.Objective) == true;

        /// <summary>The job ended: a fetch the board stopped (not done) is aborted at the record's next second with the board's cause.</summary>
        private static void Closed(GearRecord r, PendingTrip p, EndCause cause, string why)
        {
            if (cause == EndCause.Done || !p.Fetch || r.State is not (GearState.Claimed or GearState.Fetching)) { return; }
            r.AbortWhy ??= $"工作板：{EndCauses.Words(cause)}{(string.IsNullOrEmpty(why) ? "" : $"（{why}）")}";
        }
    }
}
