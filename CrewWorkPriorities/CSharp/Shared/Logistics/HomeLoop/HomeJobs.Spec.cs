// 2.22.1 P1 home loop: the Deliver and Restock kinds' board callbacks (SPEC §3.3): the free test, the cost with its three
// +infinity rules, the band, the grant, presence and the end. Every callback but NeedOf and Cost runs at the holder's
// WorkBoard.Apply (a safe point), never inside vanilla's loops.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The home kinds' spec: who may take a home job, at what cost, how its objective runs and what its end does.</summary>
    internal static partial class HomeJobs
    {
        /// <summary>
        /// The 2.20.7 home errands (RosterSweep.ErrandSource as the Errand key's sub-key) a bot already holds is home work:
        /// StorageMove 8, CarryBack 12, Restock 13, UpkeepRound 14, Overhaul 15, Refuel 16, the empties trip 27. No home job
        /// is bid to it meanwhile (no churn between the two).
        /// </summary>
        private static readonly int[] homeErrands = { 8, 12, 13, 14, 15, 16, 27 };

        /// <summary>Each granted lease's job (the job may already be off the registry when its end comes).</summary>
        private static readonly Dictionary<BoardLease, HomeJob> held = new Dictionary<BoardLease, HomeJob>();

        /// <summary>
        /// The board-solved spec of Deliver or Restock (registered in BoardKinds.Connect; 2.22.9: &lt;HomeFixes loop&gt; retired,
        /// the kind's only spec): the job's own cost, start, presence and end; the band &lt;HomeFixes jobpriority&gt; (Deliver:
        /// deliverpriority).
        /// </summary>
        public static KindSpec Spec(WorkKind kind) => new KindSpec(kind)
        {
            Solver = KindSolver.Board,
            NeedOf = NeedOf,
            Cost = Cost,
            Band = Band,
            Present = Present,
            OnGrant = Granted,
            OnEnd = Ended,
        };

        /// <summary>
        /// The free test (§3.3): the job's room; at home or aboard (FreeFlags.Aboard passes for a bot in our joined station
        /// too: Roster.WhyNot asks HomeScope.IsAtHome); busy above &lt;HomeFixes busyabove&gt; unless only idle-like (a cleanup
        /// spinning at home counts, HomeLoop.IdleLike); both hands when the offer says so; not escaping, unfit or on a trip.
        /// </summary>
        private static FreeNeed NeedOf(WorkOffer offer)
        {
            var flags = FreeFlags.Aboard | FreeFlags.IdleLikeIsFree;
            if ((offer.Needs & WorkNeeds.BothHands) != 0) { flags |= FreeFlags.BothHands; }
            return new FreeNeed(offer.Key.Kind, offer.Class, Fixes.HomeBusyAbove.Value, Leases.HullOf(offer.SiteHull), flags,
                FreeClaims.Escape | FreeClaims.Unfit | FreeClaims.Trip);
        }

        /// <summary>Seconds added to a player's delivery for a bot on a 2.20.7 home errand (a free bot goes first; a chore never blocks it).</summary>
        private const float ErrandPenalty = 60f;

        /// <summary>
        /// A bot's seconds: the job's own cost, else the chart's walk to the site; +infinity when (1) it is the sub watch (or,
        /// for a delivery, tethered aboard) and the job is in the station, (2) the station gate refuses it a station chore
        /// (HomeScope.WhyNotAt, Upkeep, quiet), or (3) it holds a 2.20.7 home errand (<see cref="homeErrands"/>). A player's
        /// Deliver is not a chore (SPEC §1.3: players win): the station's hands cap doesn't hold it back, and a home errand
        /// only adds <see cref="ErrandPenalty"/>.
        /// </summary>
        private static float Cost(Character bot, WorkOffer offer)
        {
            var job = Of(offer.Key);
            if (job == null || bot == null) { return float.PositiveInfinity; }
            bool deliver = offer.Key.Kind == WorkKind.Deliver;
            if (job.Place == HomePlace.Station)
            {
                if (SubWatch.IsWatch(bot)) { return float.PositiveInfinity; }
                if (deliver ? HomeScope.Tethered(bot) != null
                    : HomeScope.Station != null && HomeScope.WhyNotAt(bot, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) != null) { return float.PositiveInfinity; }
            }
            float extra = 0f;
            if (OnHomeErrand(bot))
            {
                if (!deliver) { return float.PositiveInfinity; }
                extra = ErrandPenalty;
            }
            float seconds = job.Cost != null ? job.Cost(bot) : Leases.HullOf(offer.SiteHull) is Hull site ? HullChart.Seconds(bot, site) : 0f;
            return float.IsNaN(seconds) ? float.PositiveInfinity : Math.Max(0f, seconds) + extra;
        }

        /// <summary>2.25.0 (W3): why <see cref="Cost"/> is infinite for this bot, in words (null: not a home job, or no reason but the walk or the job's own).</summary>
        internal static string WhyNoCost(Character bot, WorkOffer offer)
        {
            var job = Of(offer.Key);
            if (job == null || bot == null) { return null; }
            if (job.Place == HomePlace.Station && offer.Key.Kind != WorkKind.Deliver)
            {
                if (SubWatch.IsWatch(bot)) { return "留船值班"; }
                if (HomeScope.Station != null && HomeScope.WhyNotAt(bot, HomeScope.Station, HomeWork.Upkeep, false, quiet: true) is string gate) { return "哨站先不派：" + gate; }
            }
            return OnHomeErrand(bot) ? "在做別的家務" : "做不到或到不了";
        }

        /// <summary>The bot holds a 2.20.7 home errand's lease (rule 3 of the cost).</summary>
        internal static bool OnHomeErrand(Character bot)
        {
            foreach (var l in Leases.Table)
            {
                if (l.Bot == bot && l.Kind == WorkKind.Errand && Array.IndexOf(homeErrands, l.Key.Sub) >= 0) { return true; }
            }
            return false;
        }

        /// <summary>The leased objective's priority: &lt;HomeFixes jobpriority&gt; (Deliver: deliverpriority); a badly hurt bot's deferral stands.</summary>
        private static float Band(BoardLease lease, AIObjective objective, float ruled)
        {
            if (Casualty.Defers(lease.Bot, objective)) { return ruled; }
            return lease.Kind == WorkKind.Deliver ? Fixes.DeliverPriority.Value : Fixes.HomeJobPriority.Value;
        }

        /// <summary>Presence: the job's own test, else its objective alive in the bot's list.</summary>
        private static bool Present(BoardLease lease)
        {
            var job = held.TryGetValue(lease, out var j) ? j : Of(lease.Key);
            if (job?.Present != null) { return job.Present(lease); }
            return lease.Objective != null && !lease.Objective.IsCompleted && Executor.Alive(ManagerOf(lease.Bot), lease.Objective);
        }

        /// <summary>
        /// Granted: the job's Start makes the objective, added unless already alive and bound to the lease; no job any more,
        /// or no objective, releases the lease ("開始不了：…"; the job hears it in its Ended).
        /// </summary>
        private static void Granted(BoardLease lease)
        {
            var job = Of(lease.Key);
            if (job == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "工作撤回了");
                return;
            }
            held[lease] = job;
            var bot = lease.Bot;
            var manager = ManagerOf(bot);
            AIObjective objective = null;
            string why = null;
            try { objective = manager == null ? null : job.Start?.Invoke(bot); }
            catch (Exception e)
            {
                ModLog.Error($"母港工作開始（{job.Offer.Label}）", e);
                why = e.Message;
            }
            if (objective == null)
            {
                Leases.Release(lease, LeaseEnd.Released, $"開始不了：{why ?? job.Offer.Label}");
                return;
            }
            // V1 grant: the home job's lease starts it and binds it (Executor.Bind below)
            if (!Executor.Alive(manager, objective)) { manager.AddObjective(objective); }
            Executor.Bind(lease, objective);
        }

        /// <summary>
        /// Ended: an objective still under way is taken off the bot's list (no orphan runs on without its lease: a managed
        /// trip ends Removed), then the job hears how and why.
        /// </summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            var job = held.TryGetValue(lease, out var j) ? j : Of(lease.Key);
            held.Remove(lease);
            if (end == LeaseEnd.Done && job != null && job.Owner.Length > 0) { doneBy[job.Owner] = DoneBy(job.Owner) + 1; }
            var objective = lease.Objective;
            var manager = ManagerOf(lease.Bot);
            if (objective != null && !objective.IsCompleted && manager != null && Executor.Alive(manager, objective))
            {
                if (Executor.Trips.TryGet(objective, out _)) { Executor.Trips.Drop(manager, objective, TripEnd.Removed, $"母港工作結束（{why}）"); }
                else
                {
                    objective.Abandon = true;
                    manager.Objectives.Remove(objective);
                }
            }
            if (job?.Ended == null) { return; }
            try { job.Ended(lease, end, why); }
            catch (Exception e) { ModLog.Error($"母港工作結束（{job.Offer.Label}）", e); }
        }

        /// <summary>
        /// An open job this bot could take now (I9: a bot idle at home while such a job waits): open on the feed (not held,
        /// not blocked), the bot passes its free test, a finite cost and a positive neutral bid. Null: none.
        /// </summary>
        internal static HomeJob OpenFor(Character bot)
        {
            foreach (var job in list)
            {
                var key = job.Offer.Key;
                if (Leases.Holder(key) != null || !WorkFeed.TryGet(key, out var entry) || entry.State != FeedState.Open) { continue; }
                if (!WorkBoard.IsOn(key.Kind) || Roster.WhyNot(bot, NeedOf(job.Offer)) != null) { continue; }
                float seconds = Cost(bot, job.Offer);
                if (float.IsInfinity(seconds) || ClearingHouse.NeutralBid(job.Offer, seconds) <= 0f) { continue; }
                return job;
            }
            return null;
        }

        /// <summary>The bot holding a job's lease (null: open).</summary>
        internal static Character HolderOf(HomeJob job) => job == null ? null : Leases.Holder(job.Offer.Key)?.Bot;
    }
}
