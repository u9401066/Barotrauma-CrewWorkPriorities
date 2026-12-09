// contract 2.21.0 (base commit, revision 2), filled by WP2 core-runtime: the lease table (by key and by bot), the owner's
// request and draft, heartbeats, park and resume, release, tethers and the reset. Admission: Leases.Grant.cs; the 1 Hz
// sweep (presence, orders, reflexes, fitness): Leases.Sweep.cs.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One live lease: a bot's claim on a task that keeps proving itself by presence (its objective alive, or its owner's
    /// own presence test) and expires when it doesn't. Players never hold one.
    /// </summary>
    internal sealed class BoardLease
    {
        /// <summary>The task.</summary>
        public WorkKey Key;
        /// <summary>Its class when granted.</summary>
        public WorkClass Class;
        /// <summary>What holding it does.</summary>
        public LeaseHold Hold;
        /// <summary>The holder (a managed bot).</summary>
        public Character Bot;
        /// <summary>Where it is in its life.</summary>
        public LeaseState State;
        /// <summary>Game seconds it was granted.</summary>
        public double GrantedAt;
        /// <summary>Game seconds of its last heartbeat.</summary>
        public double LastBeat;
        /// <summary>Game seconds it was parked (NaN: not parked).</summary>
        public double ParkedAt = double.NaN;
        /// <summary>The objective that does the work (bound by the owner or the kind's executor; may be null for a reserve).</summary>
        public AIObjective Objective;
        /// <summary>The owner's presence test (null: the objective is alive in the bot's list or orders).</summary>
        public Func<bool> Presence;
        /// <summary>Why it was granted (Traditional Chinese: the bid's terms and the runner-up), for cwp_board why.</summary>
        public string Reason = "";
        /// <summary>Its worth when granted (<see cref="LeaseRules.Worth"/>).</summary>
        public float Worth;
        /// <summary>For a tether: the room it keeps the holder near.</summary>
        public Hull TetherHull;
        /// <summary>For a tether: walking seconds allowed from <see cref="TetherHull"/> (refreshed by its owner every second).</summary>
        public float Leash = float.PositiveInfinity;
        /// <summary>For a tether: the refusal's words ("在顧反應爐").</summary>
        public string TetherWhy = "";
        /// <summary>Bumped on every grant of the same key (a re-grant is a new lease).</summary>
        public int Epoch;
        /// <summary>The requesting owner's own end callback (a 2.20 latch clears itself when its lease expires), after the kind spec's OnEnd.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;

        /// <summary>The offer as last granted or asked again (label, site, clock).</summary>
        internal WorkOffer Offer;
        /// <summary>The free test the lease was granted on (the owner's own need, or the kind's); resuming asks it again.</summary>
        internal FreeNeed Need;
        /// <summary>In the table (false once it ended).</summary>
        internal bool Live;
        /// <summary>Game seconds it ended (NaN: live).</summary>
        internal double EndedAt = double.NaN;
        /// <summary>Why it is parked (only while parked).</summary>
        internal Leases.ParkCause Cause;
        /// <summary>The parking reason in words.</summary>
        internal string ParkWhy = "";
        /// <summary>The lease that parked it (a GrantAndPark), resumed when that one ends.</summary>
        internal BoardLease ParkedBy;
        /// <summary>Taken by the floor (a draft) rather than a bid or the owner's choice.</summary>
        internal bool Drafted;
        /// <summary>Game seconds the owner last asked for it again (a heartbeat request).</summary>
        internal double OwnerBeat;
        /// <summary>The 2.20.7 rules' value of its objective the last time the executor saw it unparked (resuming compares with it).</summary>
        internal float LastRuled = float.NaN;

        /// <summary>The kind.</summary>
        public WorkKind Kind => Key.Kind;

        /// <summary>The rules' view of it.</summary>
        public LeaseRow ToRow() => new LeaseRow(Key, Bot?.ID ?? 0, Class, Hold, State, GrantedAt, LastBeat, Worth, TetherHull?.ID ?? 0, Leash);

        /// <summary>Its label for the journal and the console ("砲位（下右）").</summary>
        internal string Label => string.IsNullOrEmpty(Offer.Label) ? WorkKinds.Label(Key.Kind) : Offer.Label;
    }

    /// <summary>
    /// The lease table (DESIGN F): who holds which task, granted either by the clearing house (board-solved kinds) or on an
    /// owner's request (owner-solved kinds: the gunnery planner, the caregiver order), arbitrated against what the bot
    /// already holds; heartbeats, park and resume, expiry, tethers, and a journal line for every change.
    /// </summary>
    internal static partial class Leases
    {
        /// <summary>Why a lease is parked: each cause has its own way back.</summary>
        internal enum ParkCause
        {
            /// <summary>Not parked.</summary>
            None,
            /// <summary>No presence for the kind's limit: resumes when its objective is ahead again, else expires.</summary>
            Absent,
            /// <summary>A player order took the holder: resumes when the order is gone.</summary>
            Ordered,
            /// <summary>A reflex took the holder: resumes when it is over, expires after 15 s (Life 3 s).</summary>
            Reflex,
            /// <summary>More important work was granted to the holder: resumes when that lease ends.</summary>
            Preempted,
            /// <summary>Its owner parked it: only its owner resumes it.</summary>
            Owner,
        }

        /// <summary>Every live lease, in grant order.</summary>
        private static readonly List<BoardLease> all = new List<BoardLease>();
        /// <summary>The live lease on each key (pinned keys are a bot's own, so one per key holds for every kind).</summary>
        private static readonly Dictionary<WorkKey, BoardLease> byKey = new Dictionary<WorkKey, BoardLease>();
        /// <summary>Each holder's live leases.</summary>
        private static readonly Dictionary<Character, List<BoardLease>> byBot = new Dictionary<Character, List<BoardLease>>();
        /// <summary>The last epoch of each key this round.</summary>
        private static readonly Dictionary<WorkKey, int> epochs = new Dictionary<WorkKey, int>();
        /// <summary>A copy of the table to iterate while leases end.</summary>
        private static readonly List<BoardLease> scratch = new List<BoardLease>();

        /// <summary>Live tethers (the executor's fast path: no tether, nothing to cap).</summary>
        internal static int TetherCount { get; private set; }
        /// <summary>Live leases.</summary>
        internal static int Count => all.Count;
        /// <summary>The live leases without a copy (iterate only where nothing can end a lease meanwhile).</summary>
        internal static IReadOnlyList<BoardLease> Table => all;

        /// <summary>
        /// An owner asks for <paramref name="bot"/> to take <paramref name="offer"/>: the board asks the bot's mind (with the
        /// alternatives counted on the owner's own <paramref name="need"/>, bots that declined this key left out), then admits
        /// it against the bot's leases (worth, stick, tenure, tether) and grants it, grants it parking the old one, or refuses
        /// with the reason in <paramref name="why"/>. Players are always refused. Asking again for a key the same bot already
        /// holds is a heartbeat (the same lease comes back, Grant). <paramref name="ended"/> is called when the lease ends
        /// (after the kind spec's OnEnd). The kind's callbacks (OnGrant, OnPark…) are queued for WorkBoard.Apply; the owner's
        /// own code after Request runs in its module tick as in 2.20.7.
        /// </summary>
        public static AdmitVerdict Request(Character bot, in WorkOffer offer, in FreeNeed need, string reason, AIObjective objective, Func<bool> presence,
            out BoardLease lease, out string why, Action<BoardLease, LeaseEnd, string> ended = null) =>
            Ask(bot, offer, need, reason, objective, presence, ended, draft: false, out lease, out why);

        /// <summary>
        /// The owner's floor: its hand list is exhausted after declines (every feasible bot declined <paramref name="offer"/>);
        /// grants it to <paramref name="bot"/> (the least unwilling) regardless of its mind, voiced with the Drafted line and
        /// journalled 規則. Never for a player; Admit's class rules still apply.
        /// </summary>
        public static AdmitVerdict Draft(Character bot, in WorkOffer offer, in FreeNeed need, string reason, AIObjective objective, Func<bool> presence,
            out BoardLease lease, out string why, Action<BoardLease, LeaseEnd, string> ended = null) =>
            Ask(bot, offer, need, reason, objective, presence, ended, draft: true, out lease, out why);

        /// <summary>A heartbeat from the owner (presence seen now).</summary>
        public static void Beat(BoardLease lease)
        {
            if (lease == null || !lease.Live) { return; }
            lease.LastBeat = Timing.TotalTime;
            lease.OwnerBeat = lease.LastBeat;
        }

        /// <summary>Parks it (the holder was taken by a reflex, an order or more urgent work); only the owner resumes it.</summary>
        public static void Park(BoardLease lease, string why)
        {
            if (lease == null || !lease.Live || lease.State == LeaseState.Parked) { return; }
            ParkNow(lease, ParkCause.Owner, why, null, Timing.TotalTime);
        }

        /// <summary>Resumes a parked lease (refused while the holder has another live exclusive lease).</summary>
        public static void Resume(BoardLease lease)
        {
            if (lease == null || !lease.Live || lease.State != LeaseState.Parked) { return; }
            if (lease.Hold == LeaseHold.Exclusive || lease.Hold == LeaseHold.Reserve)
            {
                if (CurrentOf(lease.Bot, lease) != null) { return; }
            }
            ResumeNow(lease, Timing.TotalTime);
        }

        /// <summary>Ends it; the kind's OnEnd runs (queued for the holder's next Apply) and the journal says why.</summary>
        public static void Release(BoardLease lease, LeaseEnd end, string why) => End(lease, end, why, silent: false);

        /// <summary>Ends every lease of a key (the task is resolved).</summary>
        public static void ReleaseKey(WorkKey key, LeaseEnd end, string why)
        {
            if (byKey.TryGetValue(key, out var lease)) { End(lease, end, why, silent: false); }
        }

        /// <summary>The bot's exclusive lease that isn't parked (null: none).</summary>
        public static BoardLease Of(Character bot)
        {
            if (bot == null || !byBot.TryGetValue(bot, out var list)) { return null; }
            foreach (var l in list)
            {
                if (l.Hold == LeaseHold.Exclusive && l.State != LeaseState.Parked) { return l; }
            }
            return null;
        }

        /// <summary>The bot's tether (null: none; a parked tether keeps nobody anywhere).</summary>
        public static BoardLease TetherOf(Character bot)
        {
            if (TetherCount == 0 || bot == null || !byBot.TryGetValue(bot, out var list)) { return null; }
            foreach (var l in list)
            {
                if (l.Hold == LeaseHold.Tether && l.State != LeaseState.Parked) { return l; }
            }
            return null;
        }

        /// <summary>Every live lease of a bot, or of everyone when <paramref name="bot"/> is null.</summary>
        public static IEnumerable<BoardLease> All(Character bot = null)
        {
            if (bot == null) { return all.ToArray(); }
            return byBot.TryGetValue(bot, out var list) ? list.ToArray() : Array.Empty<BoardLease>();
        }

        /// <summary>The live lease on a key (null: none).</summary>
        public static BoardLease Holder(WorkKey key) => byKey.TryGetValue(key, out var lease) ? lease : null;

        /// <summary>The bot holds a live lease of this kind.</summary>
        public static bool Holds(Character bot, WorkKind kind)
        {
            if (bot == null || !byBot.TryGetValue(bot, out var list)) { return false; }
            foreach (var l in list)
            {
                if (l.Kind == kind) { return true; }
            }
            return false;
        }

        /// <summary>Sets a tether's room, leash seconds and refusal words (the Fuel kind every second).</summary>
        public static void SetTether(BoardLease lease, Hull hull, float leash, string why)
        {
            if (lease == null || !lease.Live || lease.Hold != LeaseHold.Tether) { return; }
            lease.TetherHull = hull ?? lease.TetherHull;
            lease.Leash = float.IsNaN(leash) ? lease.Leash : Math.Max(0f, leash);
            if (!string.IsNullOrEmpty(why)) { lease.TetherWhy = why; }
        }

        /// <summary>
        /// Ends everything (board or kind switched off, three strikes, round end): each lease's spec.OnEnd(LeaseEnd.Reset) and
        /// Ended run, each in its own try/catch, so bound CWP objectives, carry claims and the owners' flags are cleared; at
        /// round start (nothing live) it only forgets.
        /// </summary>
        public static void Reset()
        {
            var ending = all.ToArray();
            Forget();
            foreach (var lease in ending)
            {
                var spec = Executor.Spec(lease.Kind);
                try { spec.OnEnd?.Invoke(lease, LeaseEnd.Reset, "重置"); }
                catch (Exception e) { ModLog.Error($"工作板重置（{WorkKinds.Label(lease.Kind)}）", e); }
                try { lease.Ended?.Invoke(lease, LeaseEnd.Reset, "重置"); }
                catch (Exception e) { ModLog.Error($"工作板重置（{WorkKinds.Label(lease.Kind)}）", e); }
            }
            epochs.Clear();
        }

        /// <summary>
        /// Ends the leases <paramref name="which"/> selects with their callbacks queued for the holders' next Apply (a kind
        /// switched off or struck out from inside the board's tick, where nothing may run now).
        /// </summary>
        internal static void ReleaseWhere(Func<BoardLease, bool> which, LeaseEnd end, string why)
        {
            // Its own list: a strike can come from inside the sweep, which iterates the scratch copy.
            var chosen = new List<BoardLease>();
            foreach (var l in all)
            {
                if (which == null || which(l)) { chosen.Add(l); }
            }
            foreach (var l in chosen) { End(l, end, why, silent: false); }
        }

        /// <summary>Clears the tables without callbacks.</summary>
        private static void Forget()
        {
            foreach (var l in all)
            {
                l.Live = false;
                l.EndedAt = Timing.TotalTime;
                // Reset's OnEnd and Ended run right after: they read the objective the lease ran.
                Executor.Detach(l);
            }
            all.Clear();
            byKey.Clear();
            byBot.Clear();
            TetherCount = 0;
        }

        /// <summary>The bot's live exclusive or reserve lease that isn't parked, other than <paramref name="except"/> (Admit's "current").</summary>
        internal static BoardLease CurrentOf(Character bot, BoardLease except = null)
        {
            if (bot == null || !byBot.TryGetValue(bot, out var list)) { return null; }
            foreach (var l in list)
            {
                if (l != except && (l.Hold == LeaseHold.Exclusive || l.Hold == LeaseHold.Reserve) && l.State != LeaseState.Parked) { return l; }
            }
            return null;
        }

        /// <summary>The bot's tether in any state (one per bot, parked or not).</summary>
        private static BoardLease AnyTetherOf(Character bot)
        {
            if (TetherCount == 0 || bot == null || !byBot.TryGetValue(bot, out var list)) { return null; }
            foreach (var l in list)
            {
                if (l.Hold == LeaseHold.Tether) { return l; }
            }
            return null;
        }

        /// <summary>Puts a new lease in the tables.</summary>
        private static void Add(BoardLease lease)
        {
            lease.Live = true;
            all.Add(lease);
            byKey[lease.Key] = lease;
            if (!byBot.TryGetValue(lease.Bot, out var list)) { byBot[lease.Bot] = list = new List<BoardLease>(2); }
            list.Add(lease);
            if (lease.Hold == LeaseHold.Tether) { TetherCount++; }
        }

        /// <summary>Takes a lease out of the tables.</summary>
        private static void Remove(BoardLease lease)
        {
            lease.Live = false;
            lease.EndedAt = Timing.TotalTime;
            all.Remove(lease);
            if (byKey.TryGetValue(lease.Key, out var same) && same == lease) { byKey.Remove(lease.Key); }
            if (lease.Bot != null && byBot.TryGetValue(lease.Bot, out var list))
            {
                list.Remove(lease);
                if (list.Count == 0) { byBot.Remove(lease.Bot); }
            }
            if (lease.Hold == LeaseHold.Tether) { TetherCount--; }
        }

        /// <summary>Ends a lease: out of the tables, unbound, the journal line (unless silent), its callbacks queued.</summary>
        private static void End(BoardLease lease, LeaseEnd end, string why, bool silent)
        {
            if (lease == null || !lease.Live) { return; }
            Remove(lease);
            // Unbound from the executor, but the queued OnEnd and Ended still see the objective it ran (Help stops its run,
            // Cover removes its go-to).
            Executor.Detach(lease);
            if (!silent) { Journal.Lease(lease, end == LeaseEnd.Expired ? Journal.VerbExpired : Journal.VerbEnded, why); }
            var spec = Executor.Spec(lease.Kind);
            var bot = lease.Bot;
            if (spec.OnEnd != null) { WorkBoard.Queue(bot, lease.Kind, () => spec.OnEnd(lease, end, why)); }
            if (lease.Ended != null) { WorkBoard.Queue(bot, lease.Kind, () => lease.Ended(lease, end, why)); }
            WorkBoard.Rerank(bot);
        }

        /// <summary>Parks a lease now; its OnPark is queued.</summary>
        private static void ParkNow(BoardLease lease, ParkCause cause, string why, BoardLease by, double now)
        {
            // A strike raised by this lease's own probe may have ended it a moment ago.
            if (!lease.Live) { return; }
            lease.State = LeaseState.Parked;
            lease.ParkedAt = now;
            lease.Cause = cause;
            lease.ParkWhy = why ?? "";
            lease.ParkedBy = by;
            Journal.Lease(lease, Journal.VerbParked, why);
            var spec = Executor.Spec(lease.Kind);
            if (spec.OnPark != null) { WorkBoard.Queue(lease.Bot, lease.Kind, () => spec.OnPark(lease, why)); }
            WorkBoard.Rerank(lease.Bot);
        }

        /// <summary>Resumes a lease now; its OnResume is queued and the holder re-ranks.</summary>
        private static void ResumeNow(BoardLease lease, double now)
        {
            if (!lease.Live) { return; }
            string was = lease.ParkWhy;
            lease.State = LeaseState.Travelling;
            lease.ParkedAt = double.NaN;
            lease.Cause = ParkCause.None;
            lease.ParkWhy = "";
            lease.ParkedBy = null;
            lease.LastBeat = now;
            Journal.Lease(lease, Journal.VerbResumed, string.IsNullOrEmpty(was) ? "" : $"（剛才：{was}）");
            var spec = Executor.Spec(lease.Kind);
            if (spec.OnResume != null) { WorkBoard.Queue(lease.Bot, lease.Kind, () => spec.OnResume(lease)); }
            WorkBoard.Rerank(lease.Bot);
        }
    }
}
