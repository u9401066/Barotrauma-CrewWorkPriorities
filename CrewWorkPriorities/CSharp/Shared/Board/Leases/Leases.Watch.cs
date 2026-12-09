// 2.21.1 (Q2 lease core): why a lease ends (4c), the absence budget (4d), the arrival watchdog and its ratio (4f, WP9 live),
// and what the objective's vanilla events say (WP9). The sweep (Leases.Sweep.cs) calls these once a second.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The lease core's 2.21.1 outcome sensing: end causes, the absence budget, the arrival watchdog, the objective's own end.</summary>
    internal static partial class Leases
    {
        /// <summary>The watchdog looks at no lease closer than this walk (seconds): a hose or a welder works from the next room.</summary>
        public const float ArriveNear = 5f;
        /// <summary>No nearer for this long (seconds) while past the arrival limit: stuck.</summary>
        public const float StillFor = 10f;
        /// <summary>A walk this much shorter (seconds) than the best so far is progress (the chart's noise is below it).</summary>
        public const float Progress = 0.5f;
        /// <summary>The arrival ratio is sampled only when the first walk was at least this long (seconds; a lease granted in its room says nothing).</summary>
        public const float RatioMinEta = 1f;
        /// <summary>Seconds a vanilla Completed or Abandoned waits before the lease ends (its owner may bind a new objective first).</summary>
        public const double EventGrace = 2.0;

        /// <summary>A bot that handed a task over as stuck isn't given it again for this long (seconds) while someone else can take it.</summary>
        public const double StalledFor = 30.0;

        /// <summary>Leases travelling to a site this sweep (the watchdog's "看了幾件").</summary>
        private static int travelling;
        /// <summary>When each bot last handed each task over as stuck (the watchdog or the absence budget, switch on).</summary>
        private static readonly Dictionary<(int Bot, WorkKey Key), double> stalled = new Dictionary<(int, WorkKey), double>();

        /// <summary>Some stuck hand-over is on record (the clearing's cheap guard before it filters its candidates).</summary>
        internal static bool AnyStalled => stalled.Count > 0;

        /// <summary>The bot handed this task over as stuck within <see cref="StalledFor"/> seconds ("換人吧": someone else first).</summary>
        internal static bool StalledRecently(Character bot, WorkKey key) =>
            bot != null && stalled.Count > 0 && stalled.TryGetValue((bot.ID, key), out double at) && Timing.TotalTime - at < StalledFor;

        /// <summary>Records a stuck hand-over (and forgets old ones).</summary>
        private static void Stalled(BoardLease lease)
        {
            if (lease.Bot == null) { return; }
            double now = Timing.TotalTime;
            if (stalled.Count > 64)
            {
                var old = new List<(int, WorkKey)>();
                foreach (var pair in stalled) { if (now - pair.Value >= StalledFor) { old.Add(pair.Key); } }
                foreach (var k in old) { stalled.Remove(k); }
            }
            stalled[(lease.Bot.ID, lease.Key)] = now;
        }

        /// <summary>Forgets the stuck hand-overs (round start).</summary>
        private static void ForgetStalled() => stalled.Clear();

        /// <summary>
        /// Sets the lease's <see cref="BoardLease.EndCause"/> before its end callbacks are queued (4c) and counts it for the round
        /// report under the mechanism that ended it; with &lt;HandoverFixes endcause="false"&gt; it stays Unknown (2.21.0).
        /// </summary>
        private static void SetCause(BoardLease lease, EndCause cause, string by)
        {
            if (!Fixes.LeaseCauses.On) { return; }
            lease.EndCause = cause;
            if (cause != EndCause.Unknown) { Audit.Count(by ?? Audit.Mechanism.Owner, "結束原因：" + EndCauses.Words(cause)); }
        }

        /// <summary>The cause an end implies when nobody named one: done, handed over, unfit, an order, more urgent work; an expiry is classified by its caller.</summary>
        private static EndCause CauseOf(LeaseEnd end) => end switch
        {
            LeaseEnd.Done => EndCause.Done,
            LeaseEnd.Released or LeaseEnd.Relieved or LeaseEnd.Player or LeaseEnd.Fallback or LeaseEnd.Reset => EndCause.Handed,
            LeaseEnd.Unfit => EndCause.Unfit,
            LeaseEnd.Ordered => EndCause.Ordered,
            LeaseEnd.Preempted => EndCause.Outranked,
            _ => EndCause.Unknown,
        };

        /// <summary>A park for a cause outside the work, expiring: the reflex, the order, the more urgent lease, the owner's own park.</summary>
        private static EndCause ParkedCause(ParkCause cause) => cause switch
        {
            ParkCause.Reflex => EndCause.Reflex,
            ParkCause.Ordered => EndCause.Ordered,
            ParkCause.Preempted => EndCause.Outranked,
            ParkCause.Owner => EndCause.Handed,
            _ => EndCause.Unknown,
        };

        /// <summary>
        /// An absent park expiring: never selected since the grant → NoShow; the mod's own 2.20.7 rules put its objective at 0
        /// or below → Ruled (not the holder's fault); a shared vanilla loop (Treat's RescueAll, the fire and leak loops) busy
        /// with another target it ranked higher → Outranked; left for an objective vanilla ranked higher that no lease holds →
        /// Outranked; otherwise (left for nothing better, or for leased work) → Stalled.
        /// </summary>
        private static EndCause AbsentCause(BoardLease lease, AIObjectiveManager manager)
        {
            if (double.IsNaN(lease.SelectedAt)) { return EndCause.NoShow; }
            // The 2.20.7 rules gave it 0 or less (AheadAgain lets it expire for that): the mod's rule, not a stuck holder.
            if (!float.IsNaN(lease.LastRuled) && lease.LastRuled <= 0f) { return EndCause.Ruled; }
            // What took it away: the Deselected event's record when it came after the last selection, else what the holder does now.
            var instead = !double.IsNaN(lease.DeselectedAt) && lease.DeselectedAt >= lease.SelectedAt && lease.DeselectedFor != null
                ? lease.DeselectedFor : manager?.CurrentObjective;
            if (instead == null || instead is AIObjectiveIdle || Roster.IdleLike(instead)) { return EndCause.Stalled; }
            var own = lease.Objective;
            if (own != null && (instead == own || Executor.InCurrent(lease.Bot, own)))
            {
                // The loop itself is at work but its presence test failed: it is on another target of the same kind that vanilla
                // ranked higher (a medic on another critical patient), which isn't being stuck.
                return SharedWork(lease) ? EndCause.Outranked : EndCause.Stalled;
            }
            foreach (var other in Executor.LeasesOf(instead))
            {
                if (other.Live) { return EndCause.Stalled; }
            }
            // Ranked higher by vanilla: its priority above what the 2.20.7 rules last gave the lease's objective (unknown: chosen, so higher).
            bool higher = float.IsNaN(lease.LastRuled) || (lease.LastRuled > 0f && instead.Priority > lease.LastRuled);
            return higher ? EndCause.Outranked : EndCause.Stalled;
        }

        /// <summary>
        /// WP9: the objective ended by itself (vanilla's Completed or Abandoned, &lt;HandoverFixes selected&gt;): the lease ends now
        /// (Done or Failed) instead of after its park and expiry. Only for a lease whose presence is its objective; an owner's or a
        /// kind's own presence test still decides for the others (they rebind or let it lapse).
        /// </summary>
        private static bool ObjectiveEnded(BoardLease lease, KindSpec spec, AIObjectiveManager manager, double now)
        {
            var watch = lease.Watch;
            if (watch == null || watch.Objective != lease.Objective || lease.Presence != null || spec.Present != null) { return false; }
            bool abandoned = !double.IsNaN(watch.AbandonedAt) && now - watch.AbandonedAt >= EventGrace;
            bool completed = !double.IsNaN(watch.CompletedAt) && now - watch.CompletedAt >= EventGrace;
            if (!abandoned && !completed) { return false; }
            // Vanilla reset it meanwhile (an objective can be revived): it is under way again; listen afresh (the sweep re-arms).
            if (Executor.Alive(manager, lease.Objective))
            {
                watch.CompletedAt = double.NaN;
                watch.AbandonedAt = double.NaN;
                return false;
            }
            End(lease, LeaseEnd.Expired, abandoned ? "原版放棄了這件工作" : "原版做完了這件工作", silent: false,
                abandoned ? EndCause.Failed : EndCause.Done, Audit.Mechanism.Vanilla, Journal.VerbEnded);
            return true;
        }

        /// <summary>4d: an absent park begins a spell of absence (from the last presence seen) and counts the park.</summary>
        private static void AbsenceBegins(BoardLease lease)
        {
            lease.AbsentFrom = double.IsNaN(lease.LastBeat) ? lease.ParkedAt : lease.LastBeat;
            lease.AbsentParks++;
        }

        /// <summary>4d: the holder came back: the spell is kept (not forgotten as in 2.21.0's reset of the heartbeat) and counted.</summary>
        private static void AbsenceEnds(BoardLease lease, double now)
        {
            if (double.IsNaN(lease.AbsentFrom)) { return; }
            (lease.Absences ??= new List<(double, double)>(4)).Add((lease.AbsentFrom, now));
            lease.AbsentFrom = double.NaN;
            lease.Resumes++;
        }

        /// <summary>Seconds the holder was absent within the budget window (closed spells and the open one); old spells are dropped.</summary>
        private static double AbsentSeconds(BoardLease lease, double now, float window)
        {
            double sum = LeaseRules.AbsentWithin(lease.AbsentFrom, now, now, window);
            var spells = lease.Absences;
            if (spells == null) { return sum; }
            // Old spells dropped in place (no closure: this runs every second for an absent holder).
            for (int i = spells.Count - 1; i >= 0; i--)
            {
                if (spells[i].To < now - window) { spells.RemoveAt(i); }
                else { sum += LeaseRules.AbsentWithin(spells[i].From, spells[i].To, now, window); }
            }
            return sum;
        }

        /// <summary>
        /// 4d: a holder that keeps coming and going (absent now, back at least once, absent more than &lt;HandoverFixes
        /// budgetseconds&gt; within budgetwindow) hands the lease over, with the cause of this absence (<see cref="AbsentCause"/>:
        /// only a stall or a no-show is recorded as stuck). An order or a reflex during the absence closes its spell: that time
        /// isn't the holder's absence, and the park then expires by its class as in 2.21.0. Off: one shadow count per lease.
        /// </summary>
        private static bool Overdrawn(BoardLease lease, AIObjectiveManager manager, bool ordered, bool reflex, double now)
        {
            if (double.IsNaN(lease.AbsentFrom)) { return false; }
            if (ordered || reflex)
            {
                (lease.Absences ??= new List<(double, double)>(4)).Add((lease.AbsentFrom, now));
                lease.AbsentFrom = double.NaN;
                return false;
            }
            if (lease.Resumes == 0) { return false; }
            double absent = AbsentSeconds(lease, now, Fixes.BudgetWindow.Value);
            if (!LeaseRules.Overdrawn(absent, lease.Resumes, Fixes.BudgetSeconds.Value)) { return false; }
            string why = $"一直斷斷續續（暫停 {lease.AbsentParks} 次，{Fixes.BudgetWindow.Value:0} 秒內缺席 {absent:0} 秒）";
            if (!Fixes.Budget.On)
            {
                if (!lease.BudgetNoted)
                {
                    lease.BudgetNoted = true;
                    Audit.Count(Audit.Mechanism.Budget, "斷斷續續（影子）");
                    Journal.Verbose(Journal.Handover, $"{lease.Label}：{lease.Bot?.Name} {why}（影子，缺席預算關）");
                }
                return false;
            }
            var cause = AbsentCause(lease, manager);
            bool stuck = cause is EndCause.Stalled or EndCause.NoShow;
            Audit.Count(Audit.Mechanism.Budget, stuck ? "斷斷續續→交出" : "斷斷續續→交出（不算他的錯）");
            if (stuck) { Stalled(lease); }
            End(lease, LeaseEnd.Expired, why, silent: false, cause, Audit.Mechanism.Budget, Journal.VerbHanded);
            return true;
        }

        /// <summary>The lease sets out for its site now (the grant, a resume, the site moving): the watchdog's clock and ETA start over.</summary>
        private static void SetOut(BoardLease lease, int site, float walk, double now)
        {
            lease.WatchSite = site;
            lease.TravelSince = now;
            lease.TravelEta = walk;
            lease.WalkBest = walk;
            lease.WalkBestAt = now;
        }

        /// <summary>
        /// 4f (WP9 live): an exclusive lease travelling past &lt;HandoverFixes watchfactor&gt; × its ETA + watchslack and no nearer
        /// for 10 s is stalled: with &lt;HandoverFixes watchdog&gt; it is handed over and the holder says so; off, one shadow line.
        /// Help (a runner fetches before it heads to the site) and tethers, reserves and the bot's own needs are not watched.
        /// A holder that isn't walking to the site for a reason of the work (<see cref="Detour"/>: fetching a suit or a tool,
        /// its own need, a shared loop at work in another room) sets out again when it is back on the way. A stuck holder
        /// nobody else could replace keeps the task (one shadow line): "換人吧" would be untrue and the same bot would get it back.
        /// </summary>
        private static void Watchdog(BoardLease lease, Character bot, AIObjectiveManager manager, double now)
        {
            if (!Watches(lease)) { return; }
            var site = HullOf(lease.Offer.SiteHull);
            if (site == null) { lease.WatchSite = 0; return; }
            float walk = HullChart.Seconds(bot, site);
            if (lease.WatchSite != site.ID)
            {
                // The site moved under a lease already measured (not the first look after the grant or a resume).
                if (lease.WatchSite != 0) { lease.TripBroken = true; }
                SetOut(lease, site.ID, walk, now);
                return;
            }
            travelling++;
            string detour = Detour(lease, bot, manager);
            if (detour != null)
            {
                if (lease.DetourWhy != detour) { Audit.Count(Audit.Mechanism.Watchdog, "繞路不算卡住：" + detour); }
                lease.DetourWhy = detour;
                lease.TripBroken = true;
                SetOut(lease, site.ID, walk, now);
                return;
            }
            lease.DetourWhy = null;
            if (float.IsNaN(lease.WalkBest) || walk < lease.WalkBest - Progress) { lease.WalkBest = walk; lease.WalkBestAt = now; }
            float limit = LeaseRules.ArrivalLimit(lease.TravelEta, Fixes.WatchFactor.Value, Fixes.WatchSlack.Value);
            double travelled = now - lease.TravelSince, still = now - lease.WalkBestAt;
            if (!LeaseRules.Stuck(travelled, limit, still, walk, ArriveNear, StillFor)) { return; }
            // Off and already written: nothing more for this lease (no line built every second).
            if (!Fixes.Watchdog.On && lease.StallNoted) { return; }
            string seen = $"前往 {travelled:0} 秒（預估 {lease.TravelEta:0} 秒、上限 {limit:0} 秒），{still:0} 秒沒有更近（還有 {walk:0.#} 秒的路）";
            if (!Fixes.Watchdog.On)
            {
                if (lease.StallNoted) { return; }
                lease.StallNoted = true;
                string shadow = $"卡住（影子）：{lease.Label}：{bot.Name} {seen}";
                Journal.Note(Journal.Handover, shadow);
                Audit.Count(Audit.Mechanism.Watchdog, "卡住（影子）");
                Audit.Note(Audit.Category.Shadow, Audit.Mechanism.Watchdog, $"stall:{lease.Key}:{lease.Epoch}", shadow);
                return;
            }
            if (!Replaceable(lease, bot))
            {
                if (lease.StallNoted) { return; }
                lease.StallNoted = true;
                string kept = $"卡住但沒人可換（照做，不交出）：{lease.Label}：{bot.Name} {seen}";
                Journal.Note(Journal.Handover, kept);
                Audit.Count(Audit.Mechanism.Watchdog, "卡住但沒人可換");
                Audit.Note(Audit.Category.Shadow, Audit.Mechanism.Watchdog, $"stall:{lease.Key}:{lease.Epoch}", kept);
                return;
            }
            Audit.Count(Audit.Mechanism.Watchdog, "卡住→交出");
            Stalled(lease);
            End(lease, LeaseEnd.Expired, $"卡住：{seen}", silent: false, EndCause.Stalled, Audit.Mechanism.Watchdog, Journal.VerbHanded);
            string text = Lines.Get("board.stalled", "我過不去那邊，換人吧。");
            WorkBoard.Defer(bot, () => Speech.Say(bot, Talk.Help, Topic.Board, text, "cwpstalled", 60f));
        }

        /// <summary>The arrival watchdog watches this lease: an exclusive one, not Help (the smoke check asks the same).</summary>
        internal static bool Watches(BoardLease lease) => lease != null && lease.Hold == LeaseHold.Exclusive && lease.Kind != WorkKind.Help;

        /// <summary>
        /// A lease whose objective is a vanilla loop that picks its own targets (Treat's RescueAll, the fire team's and the
        /// duties' fire and leak loops), whatever &lt;HandoverFixes claimspecs&gt; says about its spec: the holder can be at
        /// work on the same kind of task away from the lease's site or target.
        /// </summary>
        internal static bool SharedWork(BoardLease lease) =>
            lease != null && (Executor.Spec(lease.Kind).SharedObjective || lease.Kind is WorkKind.Treat or WorkKind.FireTeam or WorkKind.DamageDuty);

        /// <summary>
        /// Why the holder isn't walking to the site for now, by its work (null: it is, or should be): "同一個迴圈在別處做"
        /// (a shared loop current: another breach of the pool, another fire), "先拿裝備" (vanilla fetching a suit or an item
        /// on the way: a welder, an extinguisher, the suit), "自己的事" (a live pinned lease: suiting up, its own care).
        /// </summary>
        internal static string Detour(BoardLease lease, Character bot, AIObjectiveManager manager)
        {
            if (SharedWork(lease) && lease.Objective != null && Executor.InCurrent(bot, lease.Objective)) { return "同一個迴圈在別處做"; }
            var current = manager?.CurrentObjective;
            if (current != null && current.GetSubObjectivesRecursive(true).Any(o => o is AIObjectiveFindDivingGear || o is AIObjectiveGetItem)) { return "先拿裝備"; }
            if (byBot.TryGetValue(bot, out var list))
            {
                foreach (var l in list)
                {
                    if (l.Hold == LeaseHold.Pinned && l.Live && l.State != LeaseState.Parked) { return "自己的事"; }
                }
            }
            return null;
        }

        /// <summary>
        /// Someone else could take the stuck lease's task (the roster's alternatives for its need; a Life task on the life floor
        /// counts none, as when it was granted). An error counts as someone (2.21.0: always handed over).
        /// </summary>
        private static bool Replaceable(BoardLease lease, Character bot)
        {
            if ((lease.Need.Flags & FreeFlags.LifeFloor) != 0 && lease.Class == WorkClass.Life) { return false; }
            try { return Roster.Alternatives(lease.Need, bot, lease.Key) > 0; }
            catch (Exception e) { WorkBoard.Strike(lease.Kind, e); return true; }
        }

        /// <summary>4f (P4): the lease reached its site: the arrival ratio (actual ÷ first ETA) is sampled once, whatever the switches.</summary>
        private static void Arrival(BoardLease lease, double now)
        {
            if (lease.Arrived) { return; }
            lease.Arrived = true;
            // A trip broken by a park or a moving site measures the pause, not the walk: not sampled.
            if (lease.TripBroken || float.IsNaN(lease.Eta0) || float.IsInfinity(lease.Eta0) || lease.Eta0 < RatioMinEta) { return; }
            Audit.Sample(Audit.Mechanism.Watchdog, "到達÷預估", (now - lease.GrantedAt) / lease.Eta0);
        }
    }
}
