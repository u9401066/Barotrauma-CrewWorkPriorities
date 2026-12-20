using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One 2.20 owner's claims registered as leases (2.21.0 phase 3: the fire team, the damage-control duties, the door
    /// jobs): the owner still picks the bot; the book asks the board for the lease (a heartbeat when the bot already has
    /// it), keeps which lease each bot holds, releases the ones the owner dropped, and tells the owner when the board ended
    /// one (no presence, unfit…) so it drops the bot too. A refusal keeps the owner's own choice and is journalled.
    /// The owner calls it inside WorkBoard.Guard for its kind; with the kind off it calls <see cref="ReleaseAll"/>.
    /// 2.22.8 (D-8.17): kept only for the legacy switches (fireboard, doorboard, damageboard off) and P2 until D2 is met;
    /// the settle removed the helpers no caller used (Kind). 2.22.9 (D-9.2 fallback): fireboard and doorboard are kept
    /// restore switches until 2.22.10 decides, so the book stays for them (P2's use goes with P2).
    /// </summary>
    // R36 kept fireboard|doorboard 2.22.10
    internal sealed class ClaimBook
    {
        /// <summary>The same refusal line for a bot and a task at most this often (seconds).</summary>
        private const double NoteEvery = 30.0;

        /// <summary>The kind of the claims.</summary>
        private readonly WorkKind kind;
        /// <summary>Called when the board ended a bot's lease for a reason other than a reset (bot, how, why): the owner drops the bot.</summary>
        private readonly Action<Character, LeaseEnd, string> dropped;
        /// <summary>The lease each bot holds through this owner.</summary>
        private readonly Dictionary<Character, BoardLease> held = new Dictionary<Character, BoardLease>();
        /// <summary>When each bot's last lease through this owner ended (game seconds).</summary>
        private readonly Dictionary<Character, double> endedAt = new Dictionary<Character, double>();
        /// <summary>Bots whose last request was refused (the owner kept its 2.20.7 choice), with the reason.</summary>
        private readonly Dictionary<Character, string> refused = new Dictionary<Character, string>();
        /// <summary>2.21.1 (4c): why each bot's last lease through this owner ended (Unknown until the lease core classifies it).</summary>
        private readonly Dictionary<Character, EndCause> causes = new Dictionary<Character, EndCause>();
        /// <summary>Last refusal line per (bot, task).</summary>
        private readonly Dictionary<(Character, WorkKey), double> noted = new Dictionary<(Character, WorkKey), double>();
        /// <summary>Scratch list for releasing while the book changes.</summary>
        private readonly List<Character> scratch = new List<Character>();

        /// <summary>A book for one owner's claims of <paramref name="kind"/>; <paramref name="dropped"/> drops a bot whose lease the board ended.</summary>
        // R36 kept fireboard|doorboard 2.22.10
        public ClaimBook(WorkKind kind, Action<Character, LeaseEnd, string> dropped)
        {
            this.kind = kind;
            this.dropped = dropped;
        }

        /// <summary>
        /// 2.21.1 (4b, teamleased): true while the owner drops a bot whose request was refused (and journals that itself);
        /// the book's "仍照負責的功能算在…" line is then left out, as it would be wrong. Null: the owner keeps the bot (2.21.0).
        /// </summary>
        public Func<bool> DropsRefused { get; set; }

        /// <summary>How many bots hold a lease through this owner.</summary>
        public int Count => held.Count;

        /// <summary>The lease the bot holds through this owner (null: none).</summary>
        public BoardLease Of(Character bot) => bot != null && held.TryGetValue(bot, out var lease) ? lease : null;

        /// <summary>
        /// The bots that hold a lease through this owner. 2.22.4 recheck (r3a-3): the concrete key collection, so a foreach
        /// uses its struct enumerator (no allocation; IEnumerable boxed one per loop on the once-a-second fire reads).
        /// </summary>
        public Dictionary<Character, BoardLease>.KeyCollection Holders => held.Keys;

        /// <summary>The bot's last request was refused (the owner kept it on its 2.20.7 claim): the reason, null: not refused.</summary>
        public string RefusedWhy(Character bot) => bot != null && refused.TryGetValue(bot, out string why) ? why : null;

        /// <summary>
        /// 2.21.1 (4c): why the bot's last lease through this owner ended (BoardLease.EndCause as the board set it before the
        /// end callbacks; Unknown when none ended or nothing classified it). The owner's drop reads it before it penalises.
        /// </summary>
        public EndCause LastCause(Character bot) => bot != null && causes.TryGetValue(bot, out var cause) ? cause : EndCause.Unknown;

        /// <summary>The bot's lease through this owner ended within <paramref name="seconds"/>.</summary>
        public bool EndedWithin(Character bot, double seconds) => bot != null && endedAt.TryGetValue(bot, out double at) && Timing.TotalTime - at <= seconds;

        /// <summary>
        /// The owner gives (or keeps giving) <paramref name="bot"/> the task <paramref name="offer"/>: asks for the lease, or
        /// beats the one it holds; a lease on another key is released first. Grant: kept; GrantAndPark: kept, and the bot's
        /// parked lease is journalled by the grant itself ("[CWP 交班] 滅火隊@引擎室：Brady 拿到｜…（原本在 砲位（下右）→ 暫停）"); Refuse: the
        /// owner keeps its 2.20.7 choice, journalled once per 30 s. A lease that ended without the owner hearing of it yet
        /// is treated as ended now (the owner's drop runs, the verdict is Refuse). Never called for a player.
        /// </summary>
        public AdmitVerdict Hold(Character bot, in WorkOffer offer, in FreeNeed need, string reason, AIObjective objective, Func<bool> presence)
        {
            if (bot == null) { return AdmitVerdict.Refuse; }
            CountHold(kind);
            if (held.TryGetValue(bot, out var mine))
            {
                if (!Live(mine))
                {
                    causes[bot] = mine.EndCause;
                    Forget(bot);
                    dropped?.Invoke(bot, LeaseEnd.Expired, "租約已結束");
                    return AdmitVerdict.Refuse;
                }
                if (!mine.Key.Equals(offer.Key))
                {
                    Forget(bot);
                    Leases.Release(mine, LeaseEnd.Released, $"改做{offer.Label}");
                }
            }
            WorkFeed.Publish(offer);
            var verdict = Leases.Request(bot, offer, need, reason, objective, presence, out var lease, out string why, OnEnded);
            if (verdict == AdmitVerdict.Refuse || lease == null)
            {
                refused[bot] = string.IsNullOrEmpty(why) ? "被拒" : why;
                if (DropsRefused?.Invoke() != true) { NoteRefused(bot, offer, why); }
                return AdmitVerdict.Refuse;
            }
            refused.Remove(bot);
            held[bot] = lease;
            // The grant (and the park of the bot's earlier lease) is journalled once, by Leases' own grant line.
            return verdict;
        }

        /// <summary>
        /// A sub-key for the bot on <paramref name="target"/> among <paramref name="count"/> from <paramref name="first"/>: the
        /// one it holds, else the first nobody else holds (two hands on one fire or breach are two slots: one holder per key).
        /// </summary>
        public int Slot(Character bot, int target, int first = 0, int count = 16)
        {
            var mine = Of(bot);
            if (mine != null && mine.Key.Target == target && mine.Key.Sub >= first && mine.Key.Sub < first + count) { return mine.Key.Sub; }
            for (int s = first; s < first + count; s++)
            {
                if (!Taken(new WorkKey(kind, target, s), bot)) { return s; }
            }
            return first + count - 1;
        }

        /// <summary>Another bot holds this key, through this owner or on the board.</summary>
        private bool Taken(WorkKey key, Character bot)
        {
            foreach (var pair in held)
            {
                if (pair.Key != bot && pair.Value.Key.Equals(key)) { return true; }
            }
            var holder = Leases.Holder(key);
            return holder != null && holder.Bot != bot;
        }

        /// <summary>The owner dropped the bot: its lease ends (Released unless told otherwise) and the task's feed entry is resolved.</summary>
        public void Release(Character bot, LeaseEnd end, string why)
        {
            if (bot == null || !held.TryGetValue(bot, out var lease)) { return; }
            Forget(bot);
            Leases.Release(lease, end, why);
            WorkFeed.Resolve(lease.Key, end == LeaseEnd.Done ? WorkOutcome.Done : WorkOutcome.Gone, why);
        }

        /// <summary>Releases the lease of every bot the owner no longer gives a task to.</summary>
        public void ReleaseUnless(Func<Character, bool> keep, LeaseEnd end, string why)
        {
            scratch.Clear();
            foreach (var bot in held.Keys) { if (!keep(bot)) { scratch.Add(bot); } }
            foreach (var bot in scratch) { Release(bot, end, why); }
            scratch.Clear();
            foreach (var bot in refused.Keys) { if (!keep(bot)) { scratch.Add(bot); } }
            foreach (var bot in scratch) { refused.Remove(bot); }
            scratch.Clear();
        }

        /// <summary>Releases everything (the kind switched off, the claims ended); the owner keeps its 2.20.7 state.</summary>
        public void ReleaseAll(LeaseEnd end, string why) => ReleaseUnless(_ => false, end, why);

        /// <summary>Forgets every lease without releasing (round start: the board forgets its leases itself).</summary>
        public void Clear()
        {
            held.Clear();
            endedAt.Clear();
            refused.Clear();
            causes.Clear();
            noted.Clear();
        }

        /// <summary>The board ended a lease: if it is the one the bot holds through this owner, forget it and (not a reset) let the owner drop the bot.</summary>
        private void OnEnded(BoardLease lease, LeaseEnd end, string why)
        {
            var bot = lease?.Bot;
            if (bot == null || !held.TryGetValue(bot, out var mine) || mine != lease) { return; }
            causes[bot] = lease.EndCause;
            Forget(bot);
            if (end != LeaseEnd.Reset) { dropped?.Invoke(bot, end, why); }
        }

        /// <summary>Forgets the bot's lease, noting when it ended.</summary>
        private void Forget(Character bot)
        {
            held.Remove(bot);
            endedAt[bot] = Timing.TotalTime;
        }

        /// <summary>The lease is still one of its holder's live leases (parked ones included).</summary>
        private static bool Live(BoardLease lease)
        {
            if (lease?.Bot == null) { return false; }
            foreach (var l in Leases.All(lease.Bot))
            {
                if (l == lease) { return true; }
            }
            return false;
        }

        /// <summary>A refusal line, at most every 30 s per bot and task.</summary>
        private void NoteRefused(Character bot, in WorkOffer offer, string why)
        {
            double now = Timing.TotalTime;
            var key = (bot, offer.Key);
            if (noted.TryGetValue(key, out double last) && now - last < NoteEvery) { return; }
            if (noted.Count > 256) { noted.Clear(); }
            noted[key] = now;
            Journal.Note(Journal.Handover, $"{offer.Label}：{bot.Name} 沒拿到租約（{(string.IsNullOrEmpty(why) ? "被拒" : why)}）→ 仍照負責的功能算在{WorkKinds.Label(kind)}");
        }

        /// <summary>2.22.8 (K4, 認領 a): holds this round by kind, and those made while the kind's spec in force was board-solved.</summary>
        private static readonly Dictionary<WorkKind, (int All, int Solved)> holds = new Dictionary<WorkKind, (int, int)>();
        /// <summary>The level the hold counts belong to (a new round starts them over).</summary>
        private static Level holdsOf;

        /// <summary>
        /// 2.22.8 (K4, SPEC-2.22.8 §10.3 認領 a): ClaimBook holds of <paramref name="kind"/> this round (every owner's book).
        /// </summary>
        internal static int HoldsThisRound(WorkKind kind) => FreshHolds() && holds.TryGetValue(kind, out var n) ? n.All : 0;

        /// <summary>
        /// 認領 (a): holds of <paramref name="kind"/> this round made while the kind's spec in force was board-solved (the board
        /// picks; a claim then is a second picker: fireboard, doorboard, damageboard on). 0: the check holds.
        /// </summary>
        internal static int HoldsWhileSolved(WorkKind kind) => FreshHolds() && holds.TryGetValue(kind, out var n) ? n.Solved : 0;

        /// <summary>Counts one hold. No allocation once the kind is known.</summary>
        private static void CountHold(WorkKind kind)
        {
            FreshHolds();
            holds.TryGetValue(kind, out var n);
            bool solved = Executor.Spec(kind).Solver == KindSolver.Board;
            holds[kind] = (n.All + 1, n.Solved + (solved ? 1 : 0));
        }

        /// <summary>A new round (another level loaded) starts the counts over; always true (for the accessors' expressions).</summary>
        private static bool FreshHolds()
        {
            var level = Level.Loaded;
            if (ReferenceEquals(level, holdsOf)) { return true; }
            holdsOf = level;
            holds.Clear();
            return true;
        }

        /// <summary>A lease's task in words: its feed entry's label, else the kind's name.</summary>
        internal static string LabelOf(BoardLease lease)
        {
            if (lease == null) { return ""; }
            if (WorkFeed.TryGet(lease.Key, out var entry) && entry != null && !string.IsNullOrEmpty(entry.Offer.Label)) { return entry.Offer.Label; }
            return WorkKinds.Label(lease.Kind);
        }
    }
}
