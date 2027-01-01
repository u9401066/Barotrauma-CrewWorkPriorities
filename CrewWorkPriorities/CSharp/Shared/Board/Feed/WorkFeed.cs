// contract 2.21.0 (base commit), filled by WP2 core-runtime: the keyed feed with retained last value, TTL expiry, material
// change detection (an entry's version, which the board's events read) and the 256-entry cap.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Where a task stands on the board.</summary>
    internal enum FeedState
    {
        /// <summary>Waiting for someone.</summary>
        Open,
        /// <summary>Someone holds a lease on it.</summary>
        Leased,
        /// <summary>Can't be done now (the reason is on the entry).</summary>
        Blocked,
        /// <summary>Done, gone or impossible (kept a moment for the journal).</summary>
        Resolved,
        /// <summary>Not published again within its TTL.</summary>
        Expired,
    }

    /// <summary>How a publisher resolves its task.</summary>
    internal enum WorkOutcome
    {
        /// <summary>Done.</summary>
        Done,
        /// <summary>No longer needed.</summary>
        Gone,
        /// <summary>Can't be done (the reason says why).</summary>
        Impossible,
        /// <summary>2.21.1 (1g): the loss happened (the patient died, the room flooded) while the task was open; the audit has its evidence.</summary>
        Lost,
    }

    /// <summary>The feed's record of one task: its latest offer and when it was first and last heard.</summary>
    internal sealed class FeedEntry
    {
        /// <summary>The latest offer.</summary>
        public WorkOffer Offer;
        /// <summary>Game seconds of the first publish (its age).</summary>
        public double FirstSeen;
        /// <summary>Game seconds of the last publish or touch.</summary>
        public double LastHeard;
        /// <summary>Where it stands.</summary>
        internal FeedState Published;
        internal string Dependency;
        internal GoalRule Rule;
        internal GoalLink Goal;
        private string reason = "";
        public FeedState State
        {
            get => Dependency != null && Published is FeedState.Open or FeedState.Leased ? FeedState.Blocked : Published;
            set => Published = value;
        }
        /// <summary>The owner's block always survives a temporary wait on a different task.</summary>
        public string Why
        {
            get => State == FeedState.Blocked && Published != FeedState.Blocked ? Dependency : reason;
            set => reason = value;
        }
        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.7): a blocked entry's reason as a typed id, given by the publisher (None: the board reads
        /// it from <see cref="Why"/>'s known words, WorkBoard.WhyOfWords).
        /// </summary>
        public WhyId ReasonId;
        /// <summary>Bumped on every material change.</summary>
        public int Version;

        /// <summary>The entry is live (open, leased or blocked), not resolved or expired.</summary>
        internal bool IsLive => State == FeedState.Open || State == FeedState.Leased || State == FeedState.Blocked;
    }

    /// <summary>
    /// The crew work board's intake (DESIGN C): features publish the work they found, keyed and idempotent (the same
    /// offer twice is one task), and republish it every scan; a task not heard for its TTL expires. In-process,
    /// single-threaded (the game thread, from the 1 Hz board tick and the features' own updates), no persistence.
    /// </summary>
    internal static partial class WorkFeed
    {
        /// <summary>Live tasks at most; over it Chore and Upkeep go first, then Support and Station; never Life or Ship.</summary>
        public const int Cap = 256;

        /// <summary>The entries by key (live ones and those kept one sweep after they ended).</summary>
        private static Dictionary<WorkKey, FeedEntry> entries => Mine.entries;
        /// <summary>The same entries in first-publish order.</summary>
        private static List<FeedEntry> order => Mine.order;
        /// <summary>The sweep's expired entries (reused).</summary>
        private static readonly List<FeedEntry> sweepBuffer = new List<FeedEntry>();
        /// <summary>Live entries now.</summary>
        private static ref int live => ref Mine.live;

        /// <summary>Upserts the task by its key and stamps it heard now.</summary>
        public static void Publish(in WorkOffer offer)
        {
            // Nothing is kept while the board is off (no sweep would ever expire it).
            if (offer.Key.IsEmpty || !WorkBoard.Active) { return; }
            Upsert(offer);
        }

        /// <summary>The publisher's verdict: done, gone or impossible; the lease on it ends with Done.</summary>
        public static void Resolve(WorkKey key, WorkOutcome outcome, string why = "")
        {
            if (!entries.TryGetValue(key, out var e) || !e.IsLive) { return; }
            string result = Words(outcome);
            if (!string.IsNullOrWhiteSpace(why) && why != result) { result += $"（{why}）"; }
            FinishGoalTask(e, result, outcome == WorkOutcome.Done);
            e.State = FeedState.Resolved;
            e.Why = string.IsNullOrEmpty(why) ? Words(outcome) : why;
            e.LastHeard = GameClock.Now;
            live--;
            Leases.ReleaseKey(key, LeaseEnd.Done, e.Why);
        }

        /// <summary>
        /// Marks it blocked with a reason (null unblocks). 2.22.10 (§3.7): <paramref name="reason"/> is the reason's typed id for
        /// the spoken line of a dead letter (None: the board reads it from the words).
        /// </summary>
        public static void Block(WorkKey key, string why, WhyId reason = WhyId.None)
        {
            if (!entries.TryGetValue(key, out var e) || !e.IsLive) { return; }
            bool blocked = why != null;
            bool wasBlocked = e.Published == FeedState.Blocked;
            if (blocked == wasBlocked && (!blocked || (e.Why == why && e.ReasonId == reason))) { return; }
            e.State = blocked ? FeedState.Blocked : Leases.Holder(key) != null ? FeedState.Leased : FeedState.Open;
            e.Why = why ?? "";
            e.ReasonId = blocked ? reason : WhyId.None;
            e.Version = ++Mine.version;
        }

        /// <summary>The entry for a key.</summary>
        public static bool TryGet(WorkKey key, out FeedEntry entry) => entries.TryGetValue(key, out entry);

        /// <summary>Every live entry (open, leased or blocked), in publish order.</summary>
        public static IEnumerable<FeedEntry> Live()
        {
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i].IsLive) { yield return order[i]; }
            }
        }

        /// <summary>The live entries of one kind.</summary>
        public static IEnumerable<FeedEntry> OfKind(WorkKind kind)
        {
            for (int i = 0; i < order.Count; i++)
            {
                if (order[i].IsLive && order[i].Offer.Key.Kind == kind) { yield return order[i]; }
            }
        }

        /// <summary>The 1 Hz sweep: TTL expiry (twice the TTL while leased).</summary>
        public static void Sweep(double now)
        {
            sweepBuffer.Clear();
            for (int i = order.Count - 1; i >= 0; i--)
            {
                var e = order[i];
                if (!e.IsLive)
                {
                    // Kept one sweep after it ended (for the journal and cwp_board), then forgotten.
                    if (entries.TryGetValue(e.Offer.Key, out var same) && same == e) { entries.Remove(e.Offer.Key); }
                    order.RemoveAt(i);
                    continue;
                }
                bool leased = Leases.Holder(e.Offer.Key) != null;
                if (e.State != FeedState.Blocked) { e.State = leased ? FeedState.Leased : FeedState.Open; }
                double ttl = e.Offer.Ttl * (leased ? 2.0 : 1.0);
                if (now - e.LastHeard > ttl) { sweepBuffer.Add(e); }
            }
            for (int i = sweepBuffer.Count - 1; i >= 0; i--)
            {
                var e = sweepBuffer[i];
                FinishGoalTask(e, "工作過期");
                e.State = FeedState.Expired;
                e.Why = "工作過期";
                live--;
                Leases.ReleaseKey(e.Offer.Key, LeaseEnd.Reset, "工作過期");
            }
            sweepBuffer.Clear();
        }

        /// <summary>Nothing is offered any more: the board is off.</summary>
        public static void Clear()
        {
            entries.Clear();
            order.Clear();
            sweepBuffer.Clear();
            live = 0;
            Mine.ended.Clear();
            Mine.cursor = 0;
        }

        /// <summary>Live tasks now.</summary>
        public static int Count => live;

        /// <summary>Inserts or updates one offer.</summary>
        private static void Upsert(in WorkOffer offer)
        {
            double now = GameClock.Now;
            if (entries.TryGetValue(offer.Key, out var e) && e.IsLive)
            {
                if (Material(e.Offer, offer)) { e.Version = ++Mine.version; }
                e.Offer = offer;
                e.LastHeard = now;
                return;
            }
            if (live >= Cap && !MakeRoom(offer)) { return; }
            // A key that ended this second and comes back is a new task with the same identity.
            if (e != null) { order.Remove(e); }
            Mine.ended.Remove(offer.Key);
            e = new FeedEntry { Offer = offer, FirstSeen = now, LastHeard = now, State = FeedState.Open,
                Version = ++Mine.version, Rule = Requirement?.Invoke(offer.Key) ?? default };
            e.Goal = Classify?.Invoke(offer.Key) ?? default;
            e.Dependency = e.Rule.Wait();
            entries[offer.Key] = e;
            order.Add(e);
            live++;
        }

        /// <summary>
        /// Over the cap: drops the least important unleased offer of a droppable class (Chore, Upkeep, then Support, then
        /// Station) when the new one is more important; Life and Ship are never dropped (a red line instead). False: the
        /// new offer is the one dropped.
        /// </summary>
        private static bool MakeRoom(in WorkOffer offer)
        {
            FeedEntry victim = null;
            foreach (var e in order)
            {
                if (!e.IsLive || e.Offer.Class <= WorkClass.Ship || Leases.Holder(e.Offer.Key) != null) { continue; }
                if (victim == null || e.Offer.Class > victim.Offer.Class || (e.Offer.Class == victim.Offer.Class && e.Offer.Value < victim.Offer.Value)) { victim = e; }
            }
            bool newIsWorse = victim == null || offer.Class > victim.Offer.Class || (offer.Class == victim.Offer.Class && offer.Value <= victim.Offer.Value);
            if (offer.Class <= WorkClass.Ship)
            {
                if (victim == null)
                {
                    Journal.Problem($"工作板超過 {Cap} 件，生命和船的工作照收（沒有可以先丟的雜務）");
                    return true;
                }
                newIsWorse = false;
            }
            if (newIsWorse) { return false; }
            FinishGoalTask(victim, "容量不足");
            victim.State = FeedState.Expired;
            victim.Why = "工作板太滿，先丟掉";
            live--;
            return true;
        }

        /// <summary>A change the board must hear about: class, room, clock bucket, needs or hands.</summary>
        private static bool Material(in WorkOffer a, in WorkOffer b) =>
            a.Class != b.Class || a.SiteHull != b.SiteHull || a.Needs != b.Needs || a.MaxHands != b.MaxHands ||
            a.PinnedTo != b.PinnedTo || a.Advisory != b.Advisory || a.Hard != b.Hard || a.Floor != b.Floor ||
            a.Continuity != b.Continuity || ClockBucket(a.Clock) != ClockBucket(b.Clock);

        /// <summary>The clock's bucket: under 10, 30, 60, 120, 300 s, longer, none.</summary>
        internal static int ClockBucket(float clock)
        {
            if (float.IsNaN(clock) || float.IsInfinity(clock)) { return 6; }
            return clock < 10f ? 0 : clock < 30f ? 1 : clock < 60f ? 2 : clock < 120f ? 3 : clock < 300f ? 4 : 5;
        }

        /// <summary>The outcome in words (Traditional Chinese).</summary>
        private static string Words(WorkOutcome outcome) => outcome switch
        {
            WorkOutcome.Done => "做完了",
            WorkOutcome.Gone => "不需要了",
            WorkOutcome.Lost => "沒保住",
            _ => "做不到",
        };
    }
}
