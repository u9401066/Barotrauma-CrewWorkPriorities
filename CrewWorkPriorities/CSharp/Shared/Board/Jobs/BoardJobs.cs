// 2.22.2 K4 (SPEC-2.22.2-ADDENDUM §3.4; the BoardJob shape is C0's, frozen: fields may be added at the end). Board layer:
// names no feature; the pilot's sources (the ammo keeper; the post-battle salvage) are connected by App/BoardKinds.cs.
// 2.22.7 C0 (SPEC-2.22.7 §3.7, §4.2): partial (BoardJobs.Pinned.cs: pinned self-work; BoardJobs.Legacy.cs: the jobswave2=false
// adapter, K2 fills it); BoardJob gains Closed (the end with its EndCause, for leased and legacy runs alike), appended. The
// per-source cap (Weights.MaxLivePerSource, Wave2MaxLive) is K2's, for the wave-2 sources only (the older sources unchanged).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// One feature job on the board (2.22.2 §3.4): the offer (kind Job, Sub = the ErrandSource), how each bot appraises it (a
    /// bundle: to the pickup, then to the site), how a grant is carried out, whether it is still wanted, and its end.
    /// </summary>
    internal sealed class BoardJob
    {
        /// <summary>The offer (key kind Job, Target the entity, Sub the ErrandSource).</summary>
        public WorkOffer Offer;
        /// <summary>One bot's appraisal (the pickup chosen per bot, APPROX A9).</summary>
        public Func<Character, WorkOffer, Appraisal> Appraise;
        /// <summary>How a grant is carried out (vanilla objective first).</summary>
        public Func<BoardLease, Actuation> Act;
        /// <summary>Still wanted (false: withdrawn).</summary>
        public Func<bool> Wanted;
        /// <summary>The lease ended.</summary>
        public Action<BoardLease, LeaseEnd, string> Ended;
        /// <summary>2.22.2 (K4): the report's group of the job's source ("裝填", "拾回"…; empty: 工作).</summary>
        public string Group = "";
        /// <summary>Only an escort job whose own run is the automatic order. Player orders still take priority.</summary>
        public bool OwnSortie;
        /// <summary>
        /// 2.22.7 (C0, SPEC-2.22.7 §3.7, §3.8): the job ended, with its bot, its cause and the words: called after <see cref="Ended"/>
        /// for a leased run (the cause is the lease's EndCause) and, from K2's legacy adapter (<see cref="BoardJobs.Legacy"/>),
        /// for an un-leased run picked by the feature (jobswave2=false). Wave-2 sources set this one; null: not called.
        /// </summary>
        public Action<Character, EndCause, string> Closed;
        /// <summary>
        /// 2.22.7 (K2, §3.7): how one bot carries the job out, for the board's grant (the lease's bot) and the legacy adapter's
        /// pick alike; used when <see cref="Act"/> is null. Null result: nothing to do now (the grant is let go).
        /// </summary>
        public Func<Character, Actuation> ActFor;
        /// <summary>
        /// 2.22.7 (K2): the run's own fixed priority (an objective that is no trip, e.g. vanilla's single repair of the overhaul,
        /// which ranks itself near 60): the Job kind's band for a leased run and the actuator's fixed priority for a legacy one.
        /// Null, or NaN: the trip table's or vanilla's value stands.
        /// </summary>
        public Func<float> Priority;
        /// <summary>
        /// 2.22.7 review (jobs-3): with &lt;BoardFixes jobswave2="false"&gt; the legacy run of this job is held by a pinned Errand
        /// lease (<see cref="BoardJobs.LegacyClaim"/>), as the feature's 2.22.6 RosterSweep.Claim held its bot; its lapse stops the
        /// run. Set by the features whose 2.22.6 pick claimed an errand and whose legacy branch no longer does it itself.
        /// </summary>
        public bool ClaimWhenLegacy;
        /// <summary>
        /// 2.22.7 recheck 2 (r2a-5): with &lt;BoardFixes jobswave2="false"&gt;, the owner's own 2.22.6 lapse of the legacy claim
        /// (the bot given; e.g. the upkeep round's Lapsed flag, so its own rules close the round as in 2.22.6). Null: the
        /// legacy run is stopped as the owner's timeout (EndCause.Stalled).
        /// </summary>
        public Action<Character> LegacyLapse;
        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.11, §4.2): the job's own record (a folded trip table's item, target, start, stage), owned
        /// and read only by the feature that published the job; the board never looks inside. Null: none.
        /// </summary>
        public object State;
        /// <summary>
        /// 2.23.1: the most jobs of this source carried out at once (0: no limit): one solve grants no more, instead of granting
        /// them all and letting the rest go with "沒得做了".
        /// </summary>
        public int AtOnce;
        /// <summary>
        /// 2.22.10 audit (departure-1): the job's own free test (the Job kind's NeedOf), e.g. the departure recall's, which lets
        /// a wounded bot walk aboard. Null: the offer's default (<see cref="FreeNeed.For"/>).
        /// </summary>
        public Func<WorkOffer, FreeNeed> Need;
        /// <summary>
        /// 2.25.0: what the job is about now, for a key that stands for many needs (a fabricator's recipe, the crewmate who asks
        /// for the thing): empty grants rest that need, not the key's others (BoardJobs.Empty.cs). Null: the key says it all.
        /// </summary>
        public object About;
        /// <summary>2.25.0: the source itself waits after a grant that started nothing (and for how long it knows better): the board adds no rest.</summary>
        public bool OwnWait;
        /// <summary>
        /// 2.25.2: the bot has what the job asks wherever it stands (the key to the cabinet, the skill), asked before a bot ashore is
        /// sent back aboard for it (<see cref="BoardJobs.Could"/>). Null: the job asks nothing of the kind.
        /// </summary>
        public Func<Character, bool> Can;
        /// <summary>2.26.2: how a resident of the station does this job; asked before the crew. Null: the crew's alone.</summary>
        public HandPart Hand;
    }

    /// <summary>
    /// The generic job adapter (2.22.2 §3.4): features publish BoardJobs; the board solves them (kind Job, Solver Board); the
    /// actuator runs them. A job is republished every second while it is <see cref="BoardJob.Wanted"/> (its sources run from
    /// the actuator's watch, <see cref="Tick"/>) and withdrawn (resolved Gone) when it no longer is, or when it isn't
    /// republished and no live lease carries it out.
    /// &lt;BoardFixes jobs="false"&gt; (or the kind off in &lt;Board kinds&gt;): nothing is published, the owners pick as in 2.22.1.
    /// </summary>
    internal static partial class BoardJobs
    {
        /// <summary>The jobs on the board by key.</summary>
        private static Dictionary<WorkKey, BoardJob> jobs => Mine.jobs;
        /// <summary>The keys republished this second.</summary>
        private static HashSet<WorkKey> heard => Mine.heard;
        /// <summary>The job each granted lease carries out (its Ended runs even after the job was withdrawn).</summary>
        private static Dictionary<BoardLease, BoardJob> leased => Mine.leased;
        /// <summary>Keys to withdraw (reused).</summary>
        private static readonly List<WorkKey> gone = new List<WorkKey>();
        /// <summary>The features' publishers, once a second (App connects them; Board can't name the features).</summary>
        internal static Action<double> Sources;
        /// <summary>
        /// 2.23.0: why an offer is not worked now (null: it is); asked at every publish and for every held job once a second: a
        /// chore while our station is under attack (App/Wiring: StationDefence.Suspends; Board names no feature).
        /// </summary>
        internal static Func<WorkOffer, string> Suspended = offer => null;
        /// <summary>Jobs published this round, and withdrawn.</summary>
        internal static int Published { get => Mine.Published; private set => Mine.Published = value; }
        /// <summary>Jobs withdrawn this round (no longer wanted).</summary>
        internal static int Withdrawn { get => Mine.Withdrawn; private set => Mine.Withdrawn = value; }

        /// <summary>The adapter publishes now: the Job kind on the board (not in shadow, not handed to vanilla; 2.22.9: jobs retired).</summary>
        internal static bool On => WorkBoard.IsOn(WorkKind.Job);

        /// <summary>
        /// Publishes (or republishes) a job while it is wanted; false: not published (the adapter off, a key that isn't a Job's,
        /// or the job not wanted): the owner picks as on the base.
        /// </summary>
        public static bool Publish(BoardJob job)
        {
            if (job == null || !On || job.Offer.Key.Kind != WorkKind.Job || (job.Act == null && job.ActFor == null)) { return false; }
            if (job.Wanted != null && !job.Wanted()) { return false; }
            if (Suspended(job.Offer) != null) { return false; }
            var key = job.Offer.Key;
            if (RestsEmpty(job) || GivenToHand(job)) { return false; }
            // 2.22.7 (K2, §3.7, §11): a wave-2 job (Closed set) within its source's cap and the wave's total (a held key always).
            if (job.Closed != null && !heard.Contains(key) && !Admit(job.Offer)) { return false; }
            if (!jobs.ContainsKey(key)) { Published++; }
            jobs[key] = job;
            heard.Add(key);
            WorkFeed.Publish(job.Offer);
            return true;
        }

        /// <summary>The job on a key (null: none).</summary>
        internal static BoardJob Of(WorkKey key) => jobs.TryGetValue(key, out var job) ? job : null;

        /// <summary>The live jobs of one source (ErrandSource as int) now.</summary>
        internal static int CountOf(int source)
        {
            int n = 0;
            foreach (var key in jobs.Keys)
            {
                if (key.Sub == source) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Once a second (from the actuator's watch, after the board's tick): the sources publish; a job not republished or
        /// no longer wanted is withdrawn (its lease ends Done through the feed). Off: every job is withdrawn.
        /// </summary>
        internal static void Tick(double now)
        {
            heard.Clear();
            // 2.22.7 (K2): the legacy runs that stopped since the last second report their ends; the caps count again.
            SweepLegacy(now);
            ResetCaps();
            if (On)
            {
                try { Sources?.Invoke(now); }
                catch (Exception e) { Log.Problem(LogArea.Board, $"[CWP 工作板] 工作來源出錯（{e.Message}）"); }
            }
            if (jobs.Count == 0) { return; }
            gone.Clear();
            foreach (var pair in jobs)
            {
                // 2.22.2 review fix: a job a live lease carries out stays on the board while its own Wanted holds, even when
                // its source no longer lists it (the salvage item in the bot's hands, the ammo box the grant reserved): the
                // source scans for new work, the job's Wanted says whether the granted work is still worth finishing.
                bool held = !heard.Contains(pair.Key) && Held(pair.Key);
                bool wanted = heard.Contains(pair.Key) || held;
                if (wanted && pair.Value.Wanted != null)
                {
                    try { wanted = pair.Value.Wanted(); }
                    catch (Exception e)
                    {
                        Log.Problem(LogArea.Board, $"[CWP 工作板] {pair.Value.Offer.Label} 的 Wanted 出錯（{e.Message}）");
                        wanted = false;
                    }
                }
                // 2.23.0: suspended while under way: taken from its bot for something more urgent (no failure), offered again later.
                // 2.26.2: asked after Wanted: work that is done ends as done (12-24: four finished swaps were logged as called back).
                if (wanted && held && Suspended(pair.Value.Offer) is string why)
                {
                    if (Leases.Holder(pair.Key) is BoardLease lease) { Leases.Release(lease, LeaseEnd.Preempted, why); }
                    wanted = false;
                }
                if (!wanted) { gone.Add(pair.Key); }
                else if (held) { WorkFeed.Publish(pair.Value.Offer); }
            }
            foreach (var key in gone) { Withdraw(key, "不需要了"); }
            gone.Clear();
        }

        /// <summary>A live lease carries out the job on <paramref name="key"/>.</summary>
        private static bool Held(WorkKey key)
        {
            foreach (var lease in leased.Keys)
            {
                if (lease.Key.Equals(key)) { return true; }
            }
            return false;
        }

        /// <summary>A withdrawal is not a successful run. Only the last confirmed run can finish a job.</summary>
        internal static void Withdraw(WorkKey key, string why, WorkOutcome outcome = WorkOutcome.Gone)
        {
            if (!jobs.Remove(key)) { return; }
            Withdrawn++;
            WorkFeed.Resolve(key, outcome, why);
        }

        /// <summary>
        /// One bot's appraisal of a job: the job's own (a bundle: fetch then carry), else the chart's walk to the site. A bot
        /// the failure memory keeps off the job is infeasible (so the solve gives it to another rather than failing the grant).
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            if (FailMemory.Holds(bot, offer.Key, GameClock.Now) is string kept) { return Appraisal.Blocked(kept); }
            var job = Of(offer.Key);
            if (job == null) { return Appraisal.Blocked("工作已撤回"); }
            if (job.Appraise != null) { return job.Appraise(bot, offer); }
            var hull = Leases.HullOf(offer.SiteHull);
            float seconds = hull == null ? 0f : HullChart.Seconds(bot, hull);
            return float.IsInfinity(seconds) ? Appraisal.Blocked("走不到") : new Appraisal(seconds, false, 0f, default, 0f, 0f);
        }

        /// <summary>
        /// 2.25.2: the bot could do this open work once aboard: the kind's free test without the bot's place and what it does now,
        /// nothing remembered against it, and the job's own <see cref="BoardJob.Can"/> (a home job: its cost). An appraisal can't
        /// say: from ashore it refuses for the place first. For work left lying aboard with the crew ashore (OutpostHands).
        /// </summary>
        internal static bool Could(Character bot, in WorkOffer offer)
        {
            try
            {
                var spec = Executor.Spec(offer.Key.Kind);
                var need = spec.NeedOf?.Invoke(offer) ?? FreeNeed.For(offer);
                var aboard = new FreeNeed(need.Kind, need.Class, float.NaN, need.Site, need.Flags & ~(FreeFlags.Aboard | FreeFlags.MainSub), need.Claims);
                if (Roster.WhyNot(bot, aboard) != null || FailMemory.Holds(bot, offer.Key, GameClock.Now) != null) { return false; }
                return offer.Key.Kind switch
                {
                    WorkKind.Job => Of(offer.Key) is not BoardJob job || job.Can == null || job.Can(bot),
                    WorkKind.Restock or WorkKind.Deliver => spec.Cost == null || !float.IsInfinity(spec.Cost(bot, offer)),
                    _ => true,
                };
            }
            catch (Exception e) { ModLog.Error("BoardJobs.Could", e); return false; }
        }

        /// <summary>
        /// 2.22.9 (K3 merge, NOTES-K3 §1, SPEC-2.22.9 §3.10): the budget a Job key's grant counts against (null: none). App
        /// wires the escort's sortie budget (WaterFromAboard); Board names no feature, the group is a number.
        /// </summary>
        internal static Func<WorkKey, GrantBudget> JobBudget;

        /// <summary>The feature's budget (<see cref="JobBudget"/>), else the source's own number at once (<see cref="BoardJob.AtOnce"/>).</summary>
        private static GrantBudget BudgetFor(WorkKey key)
        {
            var budget = JobBudget != null ? JobBudget(key) : GrantBudget.NoBudget;
            if (budget.Group != BudgetGroup.None) { return budget; }
            int cap = Of(key)?.AtOnce ?? 0;
            return cap > 0 ? new GrantBudget(BudgetGroup.JobSource + key.Sub, cap) : GrantBudget.NoBudget;
        }

        /// <summary>The Job kind's spec: Board-solved, appraised and acted per job (the actuator runs it; the job's Ended after).</summary>
        public static KindSpec Spec() => new KindSpec(WorkKind.Job)
        {
            Solver = KindSolver.Board,
            Appraise = Appraise,
            // The bid with <BoardFixes lives> off (the base neutral bid); with it on the board's cells read Appraise (WorkBoard.Cells).
            Cost = (bot, offer) => Appraise(bot, offer) is var a && a.Feasible ? a.Seconds : float.PositiveInfinity,
            Act = Act,
            OnEnd = Ended,
            // 2.22.10 audit (departure-1): a job with its own free test asks it; the others the offer's default.
            NeedOf = offer => Of(offer.Key)?.Need is Func<WorkOffer, FreeNeed> need ? need(offer) : FreeNeed.For(offer),
            // 2.22.7 (K2): a job with its own fixed priority keeps it while leased (as Actuator.FixedPriority for an un-leased run).
            Band = (lease, objective, ruled) => leased.TryGetValue(lease, out var job) && job.Priority != null ? job.Priority() : float.NaN,
            // 2.22.9 (K3 merge): read by the clearing's budget post-pass (WorkBoard.BudgetPass) before the grants are applied.
            Budget = BudgetFor,
        };

        /// <summary>
        /// A grant: the job's actuation. None (withdrawn meanwhile, or nothing to do now: the box it appraised went to another
        /// grant of the same solve): the lease is let go at once, so the bot is free and re-appraised at the next solve
        /// (2.22.2 review fix: it stayed held with no objective until its presence lapsed, the work shown as covered).
        /// </summary>
        private static Actuation Act(BoardLease lease)
        {
            if (WorkFeed.TryGet(lease.Key, out var entry) && entry.Rule.Wait() is string wait)
            {
                if (lease.Live) { Leases.Release(lease, LeaseEnd.Preempted, wait); }
                return null;
            }
            var job = Of(lease.Key);
            Actuation act = null;
            if (job != null && (job.Act != null || job.ActFor != null))
            {
                leased[lease] = job;
                lease.Plan ??= job;
                act = job.Act != null ? job.Act(lease) : job.ActFor(lease.Bot);
                if (act == null) { NoteEmpty(job); }
                else
                {
                    NoteStarted(job);
                    NoteGranted(job, lease.Bot);
                }
            }
            // 2.22.7 (K2): a wave-2 job that gave nothing ran nothing: no Closed, no end counted. 2.22.7 merge: its own Ended still
            // runs once after the release, as for any job (K4's sources clear their lease reference there; a feature whose start
            // bound nothing must not keep it).
            bool quiet = act == null && job?.Closed != null && leased.Remove(lease);
            if (act == null && lease.Live)
            {
                const string nothing = "沒得做了（被同一輪別的指派搶先，或工作撤回）";
                Leases.Release(lease, LeaseEnd.Released, nothing);
                if (quiet)
                {
                    job.Ended?.Invoke(lease, LeaseEnd.Released, nothing);
                    WithdrawFinished(lease.Key);
                }
            }
            return act;
        }

        /// <summary>A job's lease ended (after the actuator stopped its run): the job's own Ended.</summary>
        private static void Ended(BoardLease lease, LeaseEnd end, string why)
        {
            if (!leased.TryGetValue(lease, out var job)) { return; }
            leased.Remove(lease);
            job.Ended?.Invoke(lease, end, why);
            // 2.22.7: the same end with its cause (the wave-2 sources set Closed; K2 counts it for the round line 雜務).
            if (job.Closed != null)
            {
                var cause = Refine(lease.EndCause, lease.Objective, lease.Bot, lease.Key, GameClock.Now, ref why);
                NoteEnd(job, cause, why);
                job.Closed(lease.Bot, cause, why);
            }
            if (end != LeaseEnd.Reset)
            {
                bool done = end == LeaseEnd.Done && lease.EndCause == EndCause.Done && Of(lease.Key) == job;
                WithdrawFinished(lease.Key, done);
            }
        }

        /// <summary>
        /// 2.26.0: a run just ended and the job on its key says there is nothing left to do: withdrawn now, not at the next
        /// <see cref="Tick"/>. The board solves before that, and on 12-23 it gave 37 of 147 grants for work already finished.
        /// Asked last, once the feature's own Ended and Closed have cleared what Wanted reads, and of the job that is on the
        /// key now (a source may have published it anew meanwhile). A key with more work stays: its Wanted holds.
        /// </summary>
        private static void WithdrawFinished(WorkKey key, bool done = false)
        {
            if (Leases.Holder(key) != null || Of(key)?.Wanted is not Func<bool> wanted) { return; }
            bool more;
            try { more = wanted(); }
            catch (Exception e) { ModLog.Error("BoardJobs.WithdrawFinished", e); return; }
            if (!more) { Withdraw(key, done ? "做完了" : "不需要了", done ? WorkOutcome.Done : WorkOutcome.Gone); }
        }

        /// <summary>The job a live lease carries out (null: none).</summary>
        internal static BoardJob OfLease(BoardLease lease) => lease != null && leased.TryGetValue(lease, out var job) ? job : null;

        /// <summary>The report's group of a job's lease (the job's own, else 工作).</summary>
        internal static string GroupOf(BoardLease lease) => (OfLease(lease) ?? Of(lease.Key))?.Group is string g && g.Length > 0 ? g : WorkKinds.Label(WorkKind.Job);
    }
}
