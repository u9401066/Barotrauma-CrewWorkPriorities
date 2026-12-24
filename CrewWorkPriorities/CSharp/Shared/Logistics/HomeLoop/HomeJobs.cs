// 2.22.1 P1 home loop: the registry of home jobs (SPEC §3.3). HomeJob's fields and the public methods are the contract's
// (frozen); the board's callbacks are in HomeJobs.Spec.cs. P2 publishes Deliver jobs, P3 and P4 Restock jobs, only through Publish.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One home job a feature offers: the board's offer, and how the granted bot does it (SPEC §3.3).</summary>
    internal sealed class HomeJob
    {
        /// <summary>The offer (key: Deliver or Restock, the target's entity id, the HomeTask as sub-key; value from HomeValue).</summary>
        public WorkOffer Offer;
        /// <summary>The publishing feature's mechanism words (Audit.Mechanism.Request, .Stock, .Harbor).</summary>
        public string Owner = "";
        /// <summary>Which side the work is on (Station: counted by the station gate, refused by the ship's watch).</summary>
        public HomePlace Place = HomePlace.Sub;
        /// <summary>A bot's seconds to do it (+infinity: it can't, e.g. no hands free); null: the chart's walk to the offer's site.</summary>
        public Func<Character, float> Cost;
        /// <summary>Granted: the objective the bot runs (null: it couldn't start; the lease is released and the job told).</summary>
        public Func<Character, AIObjective> Start;
        /// <summary>Presence beyond the objective being alive (null: Executor.Alive).</summary>
        public Func<BoardLease, bool> Present;
        /// <summary>The job is still wanted (checked once a second; false: withdrawn, a held lease ends Done).</summary>
        public Func<bool> Wanted;
        /// <summary>The lease ended (Done, Expired, Preempted, Player, Reset...), with why.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;
        /// <summary>2.26.2: how a resident of the station does it, asked before the crew (null: HomeJobs.Hands.cs may know, else the crew's alone).</summary>
        public HandPart Hand;
    }

    /// <summary>
    /// The home jobs on the board (SPEC §3.3): one registry for every home kind, so the loop ranks requests, stocks and
    /// the station's upkeep on one scale. Publish re-offers each live job once a second (WorkFeed ttl) while the loop is
    /// docked; the Deliver and Restock specs (BoardKinds) dispatch grant, presence and end to the job. A job is finished
    /// here when its objective completes (the feed resolves it, the lease ends Done); an objective that gives up releases
    /// the lease and the job is offered again, at most <see cref="MaxFailures"/> times. Start's objective is added to the
    /// bot's list unless it is already alive there (vanilla keeps one objective per type unless it allows more: a
    /// publisher that returns a vanilla type replaces the bot's own of that type).
    /// </summary>
    internal static partial class HomeJobs
    {
        /// <summary>A job whose objective gave up this many times is withdrawn ("試了 3 次都沒做成").</summary>
        private const int MaxFailures = 3;

        /// <summary>The live jobs by key.</summary>
        private static Dictionary<WorkKey, HomeJob> jobs => Mine.jobs;
        /// <summary>The same jobs in publish order (what <see cref="All"/> returns).</summary>
        private static List<HomeJob> list => Mine.list;
        /// <summary>How often each key's objective gave up this round.</summary>
        private static Dictionary<WorkKey, int> failures => Mine.failures;
        /// <summary>The step's copy of the list (withdrawing while walking it).</summary>
        private static readonly List<HomeJob> scratch = new List<HomeJob>();

        /// <summary>Jobs published (new keys) this round (cwp_home).</summary>
        internal static ref int Published => ref Mine.Published;
        /// <summary>Jobs whose objective completed this round (cwp_home).</summary>
        internal static ref int Finished => ref Mine.Finished;
        /// <summary>Jobs withdrawn this round (cwp_home).</summary>
        internal static ref int Withdrawn => ref Mine.Withdrawn;
        /// <summary>Jobs given up after <see cref="MaxFailures"/> this round (cwp_home).</summary>
        internal static ref int GivenUp => ref Mine.GivenUp;
        /// <summary>Held jobs that ended Done this round, by their owner's mechanism words (the docked summary's "做完").</summary>
        private static Dictionary<string, int> doneBy => Mine.doneBy;

        /// <summary>Held jobs of this owner (Audit.Mechanism's words) that ended Done this round.</summary>
        internal static int DoneBy(string owner) => owner != null && doneBy.TryGetValue(owner, out int n) ? n : 0;

        /// <summary>
        /// Offers a job (a second Publish with the same key replaces it). False when the loop takes none now (away,
        /// busy, leaving, the switch off, legacy): a Restock job only while docked, a Deliver job anywhere (a player's
        /// request aboard too, SPEC §11), both only with &lt;HomeFixes loop&gt; on and their kind on the board.
        /// </summary>
        public static bool Publish(HomeJob job)
        {
            if (job == null || job.Offer.Key.IsEmpty) { return false; }
            var key = job.Offer.Key;
            if (key.Kind != WorkKind.Deliver && key.Kind != WorkKind.Restock) { return false; }
            if (!Takes(key.Kind)) { return false; }
            // Home offers carry no clock (§3.2): they never outrank clocked work in the clearing or the sequencer.
            if (job.Offer.HasClock) { job.Offer = job.Offer.WithClock(float.PositiveInfinity); }
            if (jobs.TryGetValue(key, out var old))
            {
                int i = list.IndexOf(old);
                if (i >= 0) { list[i] = job; } else { list.Add(job); }
            }
            else
            {
                list.Add(job);
                Published++;
            }
            jobs[key] = job;
            WorkFeed.Publish(job.Offer);
            // 2.26.2: the residents are asked at the next step, before the crew.
            if ((job.Hand ??= HandFor(job)) != null && Leases.Holder(key) == null) { WorkFeed.Block(key, AskWords, WhyId.Rule); }
            return true;
        }

        /// <summary>The loop takes a new job of this kind now.</summary>
        internal static bool Takes(WorkKind kind) =>
            WorkBoard.IsOn(kind) && (kind == WorkKind.Deliver || HomeLoop.Mode == HomeMode.Docked);

        /// <summary>Withdraws a job and ends its lease (Released, with why).</summary>
        public static void Withdraw(WorkKey key, string why)
        {
            bool had = Forget(key);
            StationHands.Withdraw(key, why);
            if (Leases.Holder(key) is BoardLease lease) { Leases.Release(lease, LeaseEnd.Released, why); }
            WorkFeed.Resolve(key, WorkOutcome.Gone, why);
            if (had) { Withdrawn++; }
        }

        /// <summary>2.23.0: stops a job for something more urgent (Preempted: no failure, its publisher offers it again when there is time).</summary>
        private static void Suspend(WorkKey key, string why)
        {
            if (Leases.Holder(key) is BoardLease lease) { Leases.Release(lease, LeaseEnd.Preempted, why); }
            Withdraw(key, why);
        }

        /// <summary>The job with this key (null: none).</summary>
        public static HomeJob Of(WorkKey key) => jobs.TryGetValue(key, out var job) ? job : null;

        /// <summary>The live jobs (open or held).</summary>
        public static IReadOnlyList<HomeJob> All => list;

        /// <summary>The bot holds a station-side home job (counted by the station gate: HomeScope.CwpStationJob).</summary>
        public static bool OnStationJob(Character bot)
        {
            if (bot == null || list.Count == 0) { return false; }
            var lease = Leases.Of(bot);
            return lease != null && (lease.Kind == WorkKind.Deliver || lease.Kind == WorkKind.Restock) && Of(lease.Key)?.Place == HomePlace.Station;
        }

        /// <summary>The mechanism a Restock lease belongs to (its job's owner; the home port's when unknown).</summary>
        public static string MechanismOf(WorkKey key) => Of(key)?.Owner is string owner && owner.Length > 0 ? owner : Audit.Mechanism.HomePort;

        /// <summary>Withdraws every job <paramref name="which"/> selects (the loop leaving or away), with why.</summary>
        internal static void WithdrawWhere(Func<HomeJob, bool> which, string why)
        {
            var chosen = new List<HomeJob>();
            foreach (var job in list) { if (which(job)) { chosen.Add(job); } }
            foreach (var job in chosen) { Withdraw(job.Offer.Key, why); }
        }

        /// <summary>
        /// The loop's second (HomeLoop.Step): each job asked whether it is still wanted (no: finished Done); away a Restock
        /// job is withdrawn, leaving a station job; a held job's objective that completed finishes it, one that gave up
        /// releases the lease (withdrawn after <see cref="MaxFailures"/>); the rest is offered again (an open job the loop
        /// doesn't take now waits blocked with the mode's words, a held one keeps running).
        /// </summary>
        internal static void Step(HomeMode mode)
        {
            if (list.Count == 0) { return; }
            scratch.Clear();
            scratch.AddRange(list);
            foreach (var job in scratch)
            {
                var key = job.Offer.Key;
                if (!jobs.TryGetValue(key, out var live) || live != job) { continue; }
                if (!StillWanted(job))
                {
                    // A held job whose objective completed is finished work even when its own Wanted already says so (Harbor's
                    // carries): counted, so cwp_home's 「做完」 agrees with the docked summary (2.22.1 review).
                    bool completed = Leases.Holder(key)?.Objective is AIObjective done && done.IsCompleted;
                    if (completed) { Finished++; }
                    Finish(key, WorkOutcome.Done, completed ? "做完了" : "不需要了");
                    continue;
                }
                if (key.Kind == WorkKind.Restock && mode == HomeMode.Away) { Withdraw(key, "離港了"); continue; }
                if (mode == HomeMode.Leaving && job.Place == HomePlace.Station) { Withdraw(key, "要出港了"); continue; }
                // 2.26.2: a resident has it, or takes it now: the crew leaves it alone (also while the sub keeps the crew busy).
                if (job.Hand != null && !StationAlarm.On && Leases.Holder(key) == null && StationHands.Takes(job.Offer, job.Hand))
                {
                    WorkFeed.Publish(job.Offer);
                    WorkFeed.Block(key, HandWords, WhyId.Rule);
                    continue;
                }
                // 2.23.0 (<HomeFixes stationdefence>): a stock job under way stops too while the station is under attack, and a
                // station one while the sub needs every hand (before, "busy" only stopped new ones).
                if (key.Kind == WorkKind.Restock && Fixes.HomeStationDefence.On &&
                    (StationAlarm.On || (job.Place == HomePlace.Station && HomeScope.SubNeedsHands()))) { Suspend(key, StationAlarm.On ? "哨站警報" : "船上需要人手"); continue; }
                var lease = Leases.Holder(key);
                if (lease?.Objective is AIObjective o)
                {
                    if (o.IsCompleted)
                    {
                        Finished++;
                        Finish(key, WorkOutcome.Done, "做完了");
                        continue;
                    }
                    if (o.Abandon && !Executor.Alive(ManagerOf(lease.Bot), o) && GaveUp(job, lease)) { continue; }
                }
                WorkFeed.Publish(job.Offer);
                // 2.22.10 (NOTES-K3 §10, NOTES-K1 §2): the reason id beside the words (an incident keeps us busy, else a rule).
                WorkFeed.Block(key, lease != null || Takes(key.Kind) ? null : WaitWords(mode), mode == HomeMode.Busy ? WhyId.Busy : WhyId.Rule);
            }
            scratch.Clear();
        }

        /// <summary>The job's objective gave up: the lease released, the job withdrawn after <see cref="MaxFailures"/> (true: withdrawn).</summary>
        private static bool GaveUp(HomeJob job, BoardLease lease)
        {
            var key = job.Offer.Key;
            failures.TryGetValue(key, out int n);
            failures[key] = ++n;
            if (n >= MaxFailures)
            {
                GivenUp++;
                Withdraw(key, $"試了 {n} 次都沒做成");
                return true;
            }
            Leases.Release(lease, LeaseEnd.Released, "做不下去（原版放棄了），換人或再試");
            return false;
        }

        /// <summary>The job's Wanted, a failure counting as not wanted (logged).</summary>
        private static bool StillWanted(HomeJob job)
        {
            if (job.Wanted == null) { return true; }
            try { return job.Wanted(); }
            catch (Exception e)
            {
                ModLog.Error($"母港工作（{job.Offer.Label}）", e);
                return false;
            }
        }

        /// <summary>Takes the job off the registry and resolves its feed entry (a held lease ends Done with why).</summary>
        private static void Finish(WorkKey key, WorkOutcome outcome, string why)
        {
            Forget(key);
            WorkFeed.Resolve(key, outcome, why);
        }

        /// <summary>Takes the key off the registry (true: it was there).</summary>
        private static bool Forget(WorkKey key)
        {
            if (!jobs.TryGetValue(key, out var job)) { return false; }
            jobs.Remove(key);
            list.Remove(job);
            return true;
        }

        /// <summary>Why an open job waits in this mode (the feed's blocked words).</summary>
        private static string WaitWords(HomeMode mode) => mode switch
        {
            HomeMode.Busy => "有狀況，先不接家裡的工作",
            HomeMode.Leaving => "要出港了",
            HomeMode.Settling => "剛靠港",
            HomeMode.Away => "不在家",
            _ => "工作板沒開",
        };

        /// <summary>The bot's objective manager (null: not an AI human).</summary>
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;
    }
}
