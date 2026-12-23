// contract 2.21.0 (base commit), filled by WP2 core-runtime: the keyed feed with retained last value, TTL expiry, material
// change detection, ordered synchronous delivery with a deferred queue, and the 256-entry cap.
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

    /// <summary>What changed on the feed (delivered to subscribers in their fixed order: board, minds, journal, probes).</summary>
    internal enum FeedEvent
    {
        /// <summary>First publish of a key.</summary>
        Created,
        /// <summary>A material change (class, room, clock bucket, needs, demand).</summary>
        Updated,
        /// <summary>Resolved by its publisher.</summary>
        Resolved,
        /// <summary>Its TTL ran out.</summary>
        Expired,
        /// <summary>Over its topic's cap and dropped (never Life or Ship).</summary>
        Dropped,
        /// <summary>Blocked or unblocked.</summary>
        Blocked,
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
        public FeedState State;
        /// <summary>Why it is blocked, resolved or impossible (Traditional Chinese).</summary>
        public string Why = "";
        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.7): a blocked entry's reason as a typed id, given by the publisher (None: the board reads
        /// it from <see cref="Why"/>'s known words, WorkBoard.WhyOfWords).
        /// </summary>
        public WhyId ReasonId;
        /// <summary>Bumped on every material change.</summary>
        public int Version;
        /// <summary>Publish order (a sequence number across keys), so a recorded stream replays in the same order.</summary>
        internal long Sequence;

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
        /// <summary>Publishes made by a subscriber during delivery wait in a queue of this size (more are lost and counted).</summary>
        public const int DeferredCap = 64;

        /// <summary>The entries by key (live ones and those kept one sweep after they ended).</summary>
        private static Dictionary<WorkKey, FeedEntry> entries => Mine.entries;
        /// <summary>The same entries in first-publish order.</summary>
        private static List<FeedEntry> order => Mine.order;
        /// <summary>The subscribers, in subscription order.</summary>
        private static readonly List<Action<FeedEvent, FeedEntry>> listeners = new List<Action<FeedEvent, FeedEntry>>();
        /// <summary>Offers published by a subscriber during delivery.</summary>
        private static Queue<WorkOffer> deferred => Mine.deferred;
        /// <summary>The sweep's expired entries (reused).</summary>
        private static readonly List<FeedEntry> sweepBuffer = new List<FeedEntry>();
        /// <summary>Depth of delivery in progress.</summary>
        private static ref int delivering => ref Mine.delivering;
        /// <summary>The last publish sequence number.</summary>
        private static ref long sequence => ref Mine.sequence;
        /// <summary>Live entries now.</summary>
        private static ref int live => ref Mine.live;

        /// <summary>Publishes a subscriber made during delivery (deferred) since the round started.</summary>
        internal static int DeferredCount { get => Mine.DeferredCount; private set => Mine.DeferredCount = value; }
        /// <summary>Publishes lost because the deferred queue was full, since the round started.</summary>
        internal static int DeferredLost { get => Mine.DeferredLost; private set => Mine.DeferredLost = value; }
        /// <summary>Offers dropped over the cap since the round started.</summary>
        internal static int DroppedCount { get => Mine.DroppedCount; private set => Mine.DroppedCount = value; }

        /// <summary>Upserts the task by its key and stamps it heard now.</summary>
        public static void Publish(in WorkOffer offer)
        {
            // Nothing is kept while the board is off (no sweep would ever expire it).
            if (offer.Key.IsEmpty || !WorkBoard.Active) { return; }
            if (delivering > 0)
            {
                if (deferred.Count < DeferredCap) { deferred.Enqueue(offer); DeferredCount++; }
                else { DeferredLost++; }
                return;
            }
            Upsert(offer);
            FlushDeferred();
        }

        /// <summary>The publisher's verdict: done, gone or impossible; the lease on it ends with Done.</summary>
        public static void Resolve(WorkKey key, WorkOutcome outcome, string why = "")
        {
            if (!entries.TryGetValue(key, out var e) || !e.IsLive) { return; }
            e.State = FeedState.Resolved;
            e.Why = string.IsNullOrEmpty(why) ? Words(outcome) : why;
            e.LastHeard = GameClock.Now;
            live--;
            Leases.ReleaseKey(key, LeaseEnd.Done, e.Why);
            Deliver(FeedEvent.Resolved, e);
        }

        /// <summary>
        /// Marks it blocked with a reason (null unblocks). 2.22.10 (§3.7): <paramref name="reason"/> is the reason's typed id for
        /// the spoken line of a dead letter (None: the board reads it from the words).
        /// </summary>
        public static void Block(WorkKey key, string why, WhyId reason = WhyId.None)
        {
            if (!entries.TryGetValue(key, out var e) || !e.IsLive) { return; }
            bool blocked = why != null;
            bool wasBlocked = e.State == FeedState.Blocked;
            if (blocked == wasBlocked && (!blocked || (e.Why == why && e.ReasonId == reason))) { return; }
            e.State = blocked ? FeedState.Blocked : Leases.Holder(key) != null ? FeedState.Leased : FeedState.Open;
            e.Why = why ?? "";
            e.ReasonId = blocked ? reason : WhyId.None;
            e.Version++;
            Deliver(FeedEvent.Blocked, e);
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

        /// <summary>Adds a listener, called synchronously in subscription order; one that publishes while called is deferred to the tick's end.</summary>
        public static void Subscribe(Action<FeedEvent, FeedEntry> listener)
        {
            if (listener != null && !listeners.Contains(listener)) { listeners.Add(listener); }
        }

        /// <summary>The 1 Hz sweep: TTL expiry (twice the TTL while leased).</summary>
        public static void Sweep(double now)
        {
            FlushDeferred();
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
                e.State = FeedState.Expired;
                e.Why = "工作過期";
                live--;
                Leases.ReleaseKey(e.Offer.Key, LeaseEnd.Reset, "工作過期");
                Deliver(FeedEvent.Expired, e);
            }
            sweepBuffer.Clear();
        }

        /// <summary>Nothing is offered any more: the board is off.</summary>
        public static void Clear()
        {
            entries.Clear();
            order.Clear();
            deferred.Clear();
            sweepBuffer.Clear();
            delivering = 0;
            live = 0;
            DeferredCount = DeferredLost = DroppedCount = 0;
        }

        /// <summary>Live tasks now.</summary>
        public static int Count => live;

        /// <summary>Inserts or updates one offer (no delivery in progress).</summary>
        private static void Upsert(in WorkOffer offer)
        {
            double now = GameClock.Now;
            if (entries.TryGetValue(offer.Key, out var e) && e.IsLive)
            {
                bool material = Material(e.Offer, offer);
                e.Offer = offer;
                e.LastHeard = now;
                if (material)
                {
                    e.Version++;
                    Deliver(FeedEvent.Updated, e);
                }
                return;
            }
            if (live >= Cap && !MakeRoom(offer)) { return; }
            // A key that ended this second and comes back is a new task with the same identity.
            if (e != null) { order.Remove(e); }
            e = new FeedEntry { Offer = offer, FirstSeen = now, LastHeard = now, State = FeedState.Open, Sequence = ++sequence };
            entries[offer.Key] = e;
            order.Add(e);
            live++;
            Deliver(FeedEvent.Created, e);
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
            DroppedCount++;
            if (newIsWorse) { return false; }
            victim.State = FeedState.Expired;
            victim.Why = "工作板太滿，先丟掉";
            live--;
            Deliver(FeedEvent.Dropped, victim);
            return true;
        }

        /// <summary>A change subscribers must hear about: class, room, clock bucket, needs or hands.</summary>
        private static bool Material(in WorkOffer a, in WorkOffer b) =>
            a.Class != b.Class || a.SiteHull != b.SiteHull || a.Needs != b.Needs || a.MaxHands != b.MaxHands || ClockBucket(a.Clock) != ClockBucket(b.Clock);

        /// <summary>The clock's bucket: under 10, 30, 60, 120, 300 s, longer, none.</summary>
        internal static int ClockBucket(float clock)
        {
            if (float.IsNaN(clock) || float.IsInfinity(clock)) { return 6; }
            return clock < 10f ? 0 : clock < 30f ? 1 : clock < 60f ? 2 : clock < 120f ? 3 : clock < 300f ? 4 : 5;
        }

        /// <summary>Calls every listener in subscription order; publishes made meanwhile wait in the deferred queue.</summary>
        private static void Deliver(FeedEvent ev, FeedEntry entry)
        {
            if (listeners.Count == 0) { return; }
            delivering++;
            try
            {
                for (int i = 0; i < listeners.Count; i++)
                {
                    try { listeners[i](ev, entry); }
                    catch (Exception e) { ModLog.Error("WorkFeed 訂閱者", e); }
                }
            }
            finally { delivering--; }
        }

        /// <summary>Publishes what subscribers published during delivery (at most what was queued when it started, so it ends).</summary>
        private static void FlushDeferred()
        {
            if (delivering > 0) { return; }
            int n = deferred.Count;
            while (n-- > 0 && deferred.Count > 0) { Upsert(deferred.Dequeue()); }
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
