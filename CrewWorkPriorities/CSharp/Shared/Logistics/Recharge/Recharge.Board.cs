// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): cell and tank swaps as wave-2 board jobs (ErrandSource.Recharge, 9). What needs a swap
// is the old pick's (FindOwn, the spare scanners, FindStored); who goes is the board's. A bot's own carried gear is a job
// pinned to it (BoardJobs.Pinned: the board decides when, no other bot takes it); gear stored in a cabinet and the spare
// scanners are shared jobs. Rest layer, the feature's own priority as points (the scanner's lower rank, a medic's medical
// gear outside peace at MedicalPriority). Still one swap crew-wide: nothing is offered while one is under way, and a
// second grant in the same solve finds the job taken (no actuation, the lease is let go). The grant runs Begin (the old
// start, AIObjectiveSwap) with the lease as the claim. Wiring (C0): App/BoardKinds.Logistics calls Publish once a second.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): cell and tank swaps as wave-2 board jobs.</summary>
    internal static partial class Recharge
    {
        /// <summary>The report's group of the swap jobs.</summary>
        private const string BoardGroup = "充電"; // 2.22.7 merge: the round line 雜務's group word (NOTES-K2 §3; was "換電池")
        /// <summary>The bots' own gear is looked at this often (s; the old restock pass looked about as often).</summary>
        private const double OwnLookEvery = 5.0;
        /// <summary>At most this many stored items are offered from one scan.</summary>
        private const int StoredMax = 4;

        /// <summary>One piece of gear (or the spare scanners) offered on the board.</summary>
        private sealed class Offered
        {
            /// <summary>The gear (null for the spare scanners' job).</summary>
            public Item Gear;
            /// <summary>The bot whose own gear it is (null: stored gear or the spare scanners, shared).</summary>
            public Character Owner;
            /// <summary>The spare scanners' job (the gear is chosen per bot: HealthScanner.NextSpare).</summary>
            public bool Scanners;
            /// <summary>The swap's vanilla priority (the Rest points).</summary>
            public float Priority;
            /// <summary>Found at the last look.</summary>
            public bool Live;
            /// <summary>The offer's label (made once).</summary>
            public string Label;
            /// <summary>Its board job (made once, republished).</summary>
            public BoardJob Job;
        }

        /// <summary>The offered gear by item.</summary>
        private static readonly Dictionary<Item, Offered> offered = new Dictionary<Item, Offered>();
        /// <summary>The spare scanners' one shared job.</summary>
        private static readonly Offered spareScanners = new Offered { Scanners = true, Label = "備用掃描器換電池" };
        /// <summary>The stored gear found by the last scan (reused).</summary>
        private static readonly List<Item> storedFound = new List<Item>();
        /// <summary>Offers whose gear is gone (reused).</summary>
        private static readonly List<Item> offeredGone = new List<Item>();
        /// <summary>The next look at the bots' own gear.</summary>
        private static double nextOwnLook;

        /// <summary>
        /// Once a second (BoardJobs.Sources): the gear the last look found, while no swap is under way and nobody is boarding
        /// us; outside peace only a medic's own medical gear. At most <see cref="ChoreBoard.Cap"/> jobs.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!ChoreBoard.On || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || job != null || BoardedNow()) { return; }
            bool peace = Peace();
            if (Cadence.Due(ref nextOwnLook, now, OwnLookEvery)) { Look(now, peace); }
            int n = 0;
            foreach (var o in offered.Values)
            {
                if (!o.Live || o.Gear.Removed || (!peace && !(o.Owner != null && o.Owner.IsMedic && o.Gear.HasTag(MedicalTag)))) { continue; }
                if (n >= ChoreBoard.Cap) { return; }
                if (BoardJobs.Publish(Prepared(o))) { n++; }
            }
            if (peace && spareScanners.Live && n < ChoreBoard.Cap) { BoardJobs.Publish(Prepared(spareScanners)); }
        }

        /// <summary>
        /// The look (every <see cref="OwnLookEvery"/> s): each able managed bot's own gear (medical first; the rest in peace),
        /// whether some bot has a spare scanner to see to, and (in peace, every <see cref="ScanInterval"/> s) the stored gear.
        /// </summary>
        private static void Look(double now, bool peace)
        {
            foreach (var o in offered.Values) { o.Live = false; }
            spareScanners.Live = false;
            float priority = peace ? Settings.Priority : Math.Max(Settings.Priority, MedicalPriority);
            float scannerPriority = Math.Min(Settings.Priority, HealthScanner.Settings.Priority);
            spareScanners.Priority = scannerPriority;
            foreach (var c in Character.CharacterList)
            {
                if (!ChoreBoard.Able(c) || (!peace && !c.IsMedic) || ManagerOf(c) is not AIObjectiveManager manager || !Ready(c, manager)) { continue; }
                var (gear, _, _) = FindOwn(c, now, medical: true, peace, true, true);
                if (gear == null && peace) { (gear, _, _) = FindOwn(c, now, medical: false, peace, true, true); }
                if (gear != null) { Mark(gear, c, HealthScanner.IsScanner(gear) ? scannerPriority : priority); }
                if (peace && !spareScanners.Live && HealthScanner.NextSpare(c, now).Gear != null) { spareScanners.Live = true; }
            }
            if (peace && Cadence.Due(ref nextScan, now, ScanInterval)) { ScanStored(now); }
            if (peace)
            {
                foreach (var gear in storedFound)
                {
                    if (StoredSpent(gear, now, out _, out _, out _)) { Mark(gear, null, Settings.Priority); }
                }
            }
            offeredGone.Clear();
            foreach (var pair in offered)
            {
                if (pair.Key.Removed) { offeredGone.Add(pair.Key); }
            }
            foreach (var gear in offeredGone) { offered.Remove(gear); }
            offeredGone.Clear();
        }

        /// <summary>The stored gear with a spent tank or cell (one walk over the items, at most <see cref="StoredMax"/>).</summary>
        private static void ScanStored(double now)
        {
            long scanned = Perf.Begin();
            storedFound.Clear();
            foreach (var gear in ItemScan.World)
            {
                if (storedFound.Count >= StoredMax) { break; }
                if (StoredSpent(gear, now, out var root, out _, out _) && HomeScope.IsHome(root.Submarine)) { storedFound.Add(gear); }
            }
            Perf.End(PStored, scanned);
        }

        /// <summary>Marks <paramref name="gear"/> as offered this look (its own bot's, or shared when <paramref name="owner"/> is null).</summary>
        private static void Mark(Item gear, Character owner, float priority)
        {
            if (!offered.TryGetValue(gear, out var o))
            {
                o = new Offered { Gear = gear };
                offered[gear] = o;
            }
            if (o.Owner != owner) { o.Label = null; }
            o.Owner = owner;
            o.Priority = priority;
            o.Live = true;
            o.Label ??= owner != null ? $"換電池：{owner.Name} 的 {gear.Name}" : $"換電池：{gear.Name}";
        }

        /// <summary>The offer's job with this second's offer (pinned to the owner for its own gear).</summary>
        private static BoardJob Prepared(Offered o)
        {
            var job = o.Job ??= new BoardJob
            {
                Appraise = (bot, offer) => Appraise(o, bot),
                Act = lease => Act(o, lease),
                Wanted = () => Wanted(o),
                Ended = (lease, end, why) => Ended(o, lease),
                Group = BoardGroup,
                Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
            };
            var key = new WorkKey(WorkKind.Job, o.Scanners ? Submarine.MainSub?.ID ?? 0 : o.Gear.ID, (int)ErrandSource.Recharge);
            int site = o.Scanners ? 0 : (o.Gear.RootContainer ?? o.Gear).CurrentHull?.ID ?? 0;
            job.Offer = new WorkOffer(key, o.Label, "Recharge", LeaseRules.ClassValue(WorkClass.Upkeep), siteHull: site, cls: WorkClass.Upkeep, ttl: 3f,
                stake: ChoreBoard.Rest(o.Priority));
            return o.Owner != null ? BoardJobs.Pinned(job, o.Owner) : job;
        }

        /// <summary>
        /// The old pick's tests as an appraisal: able, ready (a hand free, at home); its own gear only for its owner; stored gear
        /// the bot may open (its side, the home gate, access); a spare scanner this bot would see to. Seconds: the walk there.
        /// </summary>
        private static Appraisal Appraise(Offered o, Character bot)
        {
            if (!ChoreBoard.Able(bot) || ManagerOf(bot) is not AIObjectiveManager manager || !Ready(bot, manager)) { return Appraisal.Blocked("手上沒空或不在家"); }
            if (o.Scanners)
            {
                var (scanner, _) = HealthScanner.NextSpare(bot, Timing.TotalTime);
                return scanner == null ? Appraisal.Blocked("沒有要換的備用掃描器") : ChoreBoard.Trip(bot, null, (scanner.RootContainer ?? scanner).CurrentHull, WorkClass.Upkeep);
            }
            if (o.Owner != null) { return bot == o.Owner ? ChoreBoard.Trip(bot, null, bot.CurrentHull, WorkClass.Upkeep) : Appraisal.Blocked("是別人身上的"); }
            var root = o.Gear.RootContainer;
            if (root == null || !MayServe(bot, o.Gear, root)) { return Appraisal.Blocked("拿不到"); }
            return ChoreBoard.Trip(bot, null, root.CurrentHull, WorkClass.Upkeep);
        }

        /// <summary>
        /// The grant: the gear as it is now (a spare scanner chosen for this bot), then Begin with the lease. Nothing to swap
        /// now, a swap already under way, or no fresh one: no actuation (the board lets the lease go).
        /// </summary>
        private static Actuation Act(Offered o, BoardLease lease)
        {
            var bot = lease.Bot;
            double now = Timing.TotalTime;
            if (job != null || bot == null || !ChoreBoard.On || ManagerOf(bot) is not AIObjectiveManager manager || !Ready(bot, manager)) { return null; }
            Item gear = o.Gear, spent;
            bool battery;
            if (o.Scanners)
            {
                (gear, spent) = HealthScanner.NextSpare(bot, now);
                battery = true;
                if (gear == null) { return null; }
            }
            else if (o.Owner == null)
            {
                if (!StoredSpent(gear, now, out var root, out spent, out battery) || !MayServe(bot, gear, root)) { return null; }
            }
            else
            {
                spent = SpentIn(gear, out battery);
                if (spent == null && !EmptyCellSlot(gear)) { return null; }
                if (spent == null) { battery = true; }
            }
            if (!Begin(manager, bot, gear, spent, battery, o.Priority, Peace(), now, lease) || job?.Lease != lease) { return null; }
            return ChoreBoard.Bound(job.Objective, (float)(JobTimeout + ReturnTimeout));
        }

        /// <summary>Still wanted: its swap is the one under way (the lease's), or nothing is under way and the last look found it.</summary>
        private static bool Wanted(Offered o)
        {
            if (!ChoreBoard.On || !Settings.Enabled) { return false; }
            if (job != null) { return job.Lease != null && o.Job != null && job.Lease.Key.Equals(o.Job.Offer.Key); }
            return o.Live && (o.Scanners || !o.Gear.Removed);
        }

        /// <summary>A swap's lease ended (done, failed, taken by the board): the swap is settled now, as the per-second follow-up would (<see cref="Finish"/>).</summary>
        private static void Ended(Offered o, BoardLease lease)
        {
            var current = job;
            if (current == null || current.Lease != lease) { return; }
            double limit = current.Objective.Swapped && !current.Objective.IsCompleted ? JobTimeout + ReturnTimeout : JobTimeout;
            Finish(current, ManagerOf(current.Bot), false, limit, Timing.TotalTime);
        }

        /// <summary>A bot's objective manager (null: not a human AI).</summary>
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        /// <summary>Round start: the board's side forgotten.</summary>
        private static void ResetBoard()
        {
            offered.Clear();
            storedFound.Clear();
            offeredGone.Clear();
            spareScanners.Live = false;
            spareScanners.Job = null;
            nextOwnLook = 0;
        }
    }
}
