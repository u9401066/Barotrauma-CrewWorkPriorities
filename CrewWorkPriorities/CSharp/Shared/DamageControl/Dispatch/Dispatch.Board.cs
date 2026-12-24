// 2.22.2 (K4, ADDENDUM §3.3): the damage-control duties onto the work board. The dispatch no longer picks: each threat's job
// becomes `hands` DamageDuty offers (one key each, MaxHands 1) with an explicit stake (§4.2, APPROX in its shares), the board
// solves them and the actuator runs each grant's vanilla objective (Dispatch.Actuate.cs). 2.22.9 (D-9.1): the only path;
// P1/P2 (the 2.20.7 pick, its claims, the 派工比對 comparison and OldPathMeter) are deleted, and with the board off or
// DamageDuty handed to vanilla nothing is offered: vanilla's loops act (REFERENCES R134).
// The dispatch's tuned rules are cells here, never copies: Qualifies (welder, allotment, tether, skill, the designated
// reactor hand), the feasibility statics (TaskSpawner.LeakDenied, RepairRules.Denied, WeldReach, StayInside) and the
// quotas (reactor hands minus the occupied, pump hands) as the number of keys.
// CWP102: no number in this file but 0, 1 and 0.5; the model's numbers are Weights' (Domain/Scheduling/Weights.cs).
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>The damage duties on the work board (ADDENDUM §3.3): the offers, the cells, the grants as duties.</summary>
    internal static partial class Dispatch
    {
        /// <summary>One published duty offer: its job, its target (the gap, the device, the pump's item), its site and the offer.</summary>
        private sealed class BoardDuty
        {
            /// <summary>The threat's job (refreshed each second).</summary>
            public Job Job;
            /// <summary>The gap, the device or the pump's item.</summary>
            public Entity Target;
            /// <summary>The room the work is in.</summary>
            public Hull Site;
            /// <summary>The offer as published.</summary>
            public WorkOffer Offer;
        }

        /// <summary>The duty offers published (kept while a lease holds the key).</summary>
        private static Dictionary<WorkKey, BoardDuty> offered => Mine.offered;
        /// <summary>The keys published this second.</summary>
        private static HashSet<WorkKey> offeredNow => Mine.offeredNow;
        /// <summary>Scratch: keys to withdraw.</summary>
        private static readonly List<WorkKey> offeredGone = new List<WorkKey>();
        /// <summary>This second's hands (the dispatch's Crew), by bot: the cells read their rules.</summary>
        private static Dictionary<Character, Hand> handOf => Mine.handOf;
        /// <summary>Scratch: bots holding a duty lease this second.</summary>
        private static readonly HashSet<Character> leased = new HashSet<Character>();
        /// <summary>Scratch: the idle pumps.</summary>
        private static List<Pump> idlePumps => Mine.idlePumps;
        /// <summary>Someone of the crew is in urgent need this second (medics take no duty).</summary>
        private static ref bool boardUrgent => ref Mine.boardUrgent;
        /// <summary>
        /// The board decides the duties and the actuator runs them (ADDENDUM §3.3, SPEC M5): the dispatch on and the board on for
        /// DamageDuty. 2.22.9 (D-9.1, D1): the only path; false (the board off or in shadow, DamageDuty handed to vanilla after
        /// strikes or actuator misses): the dispatch gives nothing and its rules step aside, vanilla's loops act.
        /// </summary>
        internal static bool BoardDecides => On && WorkBoard.IsOn(WorkKind.DamageDuty);

        /// <summary>
        /// The board gives out the sealing of a breach it has an offer for, alarm or not (2.27.0; <see cref="BoardDecides"/> is
        /// this with damage control running, when it gives out every duty).
        /// </summary>
        internal static bool SealsOnBoard => Config.Enabled && Config.IsAuthority && WorkBoard.IsOn(WorkKind.DamageDuty);

        /// <summary>
        /// ADDENDUM §3.3: the board-solved DamageDuty spec. 2.22.9 (D-9.1): the only DamageDuty spec (M5's ActuatedSpec, the
        /// dispatch's own pick, is deleted with &lt;ActuatorFixes damage&gt; and &lt;BoardFixes damageboard&gt;).
        /// </summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.DamageDuty)
        {
            Solver = KindSolver.Board,
            SharedObjective = true,
            ParkCap = false,
            NeedOf = NeedOf,
            Appraise = Appraise,
            Cost = Cost,
            Act = Actuate,
            Band = Band,
            Present = PresentOnBoard,
            // 2.22.8 (K4, W1–W3): a Seal run's end (焊料用完, the WeldDry note, the stall's verdict; Dispatch.Seal.cs).
            OnEnd = SealEnded,
        };

        /// <summary>An actuated duty's objective ranks at the duty priority (as 2.22.1 raised the loop); one the actuator didn't start keeps the rules' value.</summary>
        private static float Band(BoardLease lease, AIObjective objective, float ruled) =>
            Actuator.Of(lease) == null || Casualty.Defers(lease.Bot, objective) ? ruled : Math.Max(ruled, DutyPriority);

        /// <summary>The roster's part of the free test: as the dispatch's (DutyNeed), at the offer's room.</summary>
        private static FreeNeed NeedOf(WorkOffer offer) =>
            new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, Leases.HullOf(offer.SiteHull), DutyNeed.Flags, DutyNeed.Claims);

        /// <summary>
        /// Presence: the actuator's run while the bot acts on it (2.22.2 review fix: current, or ranked at the duty's priority,
        /// within the dispatch's hold, as the base's reassign guard; a run vanilla holds at 0 parks and expires), else the
        /// duty's old objective in the bot's list (the reactor's controls).
        /// </summary>
        private static bool PresentOnBoard(BoardLease lease)
        {
            if (lease?.Bot == null) { return false; }
            if (Actuator.Of(lease) is Actuator.ActRun run) { return ActingOnRun(lease, run.Objective, GameClock.Now); }
            return duties.ContainsKey(lease.Bot) && DutyObjective((lease.Bot.AIController as HumanAIController)?.ObjectiveManager, lease.Bot) != null;
        }

        /// <summary>This second's hands for the cells (RefreshDuties, right after Crew).</summary>
        private static void Remember(List<Hand> crew, bool urgentPatient)
        {
            handOf.Clear();
            boardUrgent = urgentPatient;
            foreach (var hand in crew)
            {
                if (hand.Who is Character c) { handOf[c] = hand; }
            }
        }

        /// <summary>
        /// The board's cell for a bot and a duty offer (K2 reads it): not a hand now (CanTake), not qualified (Qualifies: a medic while someone
        /// is in urgent need, welder, allotment, tether, skill, the designated reactor hand), the failure memory,
        /// or the feasibility statics → blocked; else the chart's walk and the route's risk (HazardMap).
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            if (bot == null || !offered.TryGetValue(offer.Key, out var d)) { return Appraisal.Blocked("工作撤回了"); }
            if (!handOf.TryGetValue(bot, out var hand)) { return Appraisal.Blocked("現在不能派損管"); }
            if (!Fits(hand, d)) { return Appraisal.Blocked(boardUrgent && hand.Medic ? "有人急需治療（醫護先顧傷患）" : d.Job.Duty == Duty.Seal ? "不能焊這裡" : "修不了這個"); }
            float method = float.NaN;
            string why = FailMemory.Holds(bot, offer.Key, GameClock.Now) ?? Denied(bot, d, out method);
            if (why != null) { return Appraisal.Blocked(why); }
            // 2.22.2 review fix (A7): running for Life and Ship duties; the hard rules block as in the board's shared appraisal.
            bool running = d.Offer.Stake.Layer != Layer.Rest, exact = false;
            // 2.22.8 (K4, weldboard): an outside trip or a foam grenade brings its own seconds (WeldReach.BoardMethod).
            float seconds = !float.IsNaN(method) ? method : d.Site != null ? HullChart.Seconds(bot, d.Site, running, out exact) : 0f;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, d.Site?.ID ?? 0, d.Offer.Stake.WorkSeconds, running, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            return new Appraisal(Math.Max(0f, seconds), exact, Combine(parts), parts, 0f, 0f);
        }

        /// <summary>
        /// The hand can take the duty at all: <see cref="Qualifies"/>; a breach out of the welders' reach from inside asks for a
        /// welder and the leash only, because the seal guard gives nobody a room for it (<see cref="SealGuard.HeldWhy"/> says what
        /// of its rules still holds there).
        /// </summary>
        private static bool Fits(Hand hand, BoardDuty d) => d.Target is Gap gap && WeldReach.Holds(gap)
            ? hand.Welder && !(boardUrgent && hand.Medic) && !(hand.Barred?.Invoke(d.Job) ?? false)
            : Qualifies(hand, d.Job, boardUrgent);

        /// <summary>
        /// The neutral cost in seconds (the board's cells read the stakes and Appraise): the walk, the work (a seal by the bot's
        /// weld skill), and the dispatch's old preferences as seconds (<see cref="PreferSeconds"/>: medics last at the leaks, the
        /// designated hand at the reactor, non-welders at the pumps, vanilla's skill threshold for devices).
        /// </summary>
        private static float Cost(Character bot, WorkOffer offer)
        {
            var a = Appraise(bot, offer);
            if (!a.Feasible || !offered.TryGetValue(offer.Key, out var d) || !handOf.TryGetValue(bot, out var hand)) { return float.PositiveInfinity; }
            float work = d.Offer.Stake.WorkSeconds;
            if (d.Job.Duty == Duty.Seal) { work /= Math.Max(hand.Seal, 0.5f); }
            bool preferred = d.Job.Duty switch
            {
                Duty.Seal => !hand.Medic,
                Duty.Power => hand.Designated || !d.Job.Designated,
                Duty.Pumps => !hand.Welds,
                _ => (hand.Skill?.Invoke(d.Job) ?? 0.5f) >= RequiredSkill
            };
            return a.Seconds + work + (preferred ? 0f : PreferSeconds);
        }

        /// <summary>
        /// The feasibility statics for the duty's target (called, never copied); null: allowed. A breach also asks how this bot
        /// would seal it (WeldReach.BoardMethod: outside or foam, with <paramref name="seconds"/>; nothing: why); NaN seconds:
        /// the walk decides.
        /// </summary>
        private static string Denied(Character bot, BoardDuty d, out float seconds)
        {
            seconds = float.NaN;
            switch (d.Target)
            {
                case Gap gap:
                    if (gap.Removed || gap.Open <= 0f) { return "破洞已經補好"; }
                    bool held = WeldReach.Holds(gap);
                    if (held && !WeldReach.OnBoard) { return "要從外面焊"; }
                    // 2.25.2 (fightback): sealing from inside goes on under fire: nobody leaves the ship for it (the welder who would
                    // drift out is turned back by StayInside.WeldPostfix), and the seal guard lets a room being hit wait.
                    if (!held && (TaskSpawner.LeakDenied(bot, gap) ?? (!Fixes.FightBack.On && !gap.IsRoomToRoom ? StayInside.Holds : null)) is string no) { return no; }
                    if (held && !MaySealAt(bot, gap)) { return "哨站不給焊"; }
                    var method = WeldReach.BoardMethod(bot, gap, out seconds, out string way);
                    return method == WeldReach.Method.None ? way : held ? SealGuard.HeldWhy(bot, gap, method == WeldReach.Method.Foam) : null;
                case Item item when item.GetComponent<Pump>() != null:
                    // Ref R3: vanilla's AIObjectiveOperateItem.GetPriority is 0 for an item in another sub (non-order).
                    return item.Submarine != bot.Submarine ? "泵浦在另一艘船上" : null;
                case Item item:
                    if (d.Job.Duty == Duty.Power && item.Condition > 0f) { return null; }
                    // 2.22.2 review fixes: the triage set it aside for this bot (an outage first; the loop's own filter), or
                    // someone else is repairing it (vanilla completes a second repairer's objective at once, ds 89206).
                    if (DamageControl.IsDeferred(item, bot)) { return "先修斷電的裝置"; }
                    if (AIObjectiveRepairItems.IsItemRepairedByAnother(bot, item)) { return "別人在修"; }
                    return RepairRules.Denied(bot, item, quiet: true);
            }
            return null;
        }

        /// <summary>
        /// Once a second after the plan: every threat's job as `hands` offers, each with its stake (damage control running), and
        /// the breaches out of reach from inside (alarm or not); the keys no longer published are withdrawn (a key a lease still
        /// holds stays known until the lease ends, and a sealing under way is offered on, <see cref="Unfinished"/>).
        /// </summary>
        private static void Publish()
        {
            offeredNow.Clear();
            sealOffered.Clear();
            var w = Weights.Default;
            if (BoardDecides)
            {
                int aboard = Aboard();
                int pumps = 0;
                foreach (var job in openJobs)
                {
                    if (job.Hands <= 0) { continue; }
                    switch (job.Duty)
                    {
                        case Duty.Seal: PublishSeal(job, aboard, w); break;
                        case Duty.Pumps: pumps += PublishPumps(job, Settings.PumpHands - pumps, aboard, w); break;
                        case Duty.Power: PublishItem(job, ReactorQuota(job), aboard, w); break;
                        default: PublishItem(job, job.Hands, aboard, w); break;
                    }
                }
            }
            if (SealsOnBoard) { PublishHeld(w); }
            if (BoardDecides) { CheckSealOffers(); }
            offeredGone.Clear();
            foreach (var key in offered.Keys)
            {
                if (!offeredNow.Contains(key)) { offeredGone.Add(key); }
            }
            foreach (var key in offeredGone)
            {
                if (SealsOnBoard && Leases.Holder(key) is BoardLease l && l.Live && (Unfinished(offered[key]) || BoardDecides)) { continue; }
                WorkFeed.Resolve(key, WorkOutcome.Gone, "破洞補好了，或威脅沒了");
                offered.Remove(key);
            }
        }

        /// <summary>
        /// The pump job: the idle pumps (as the pump threat counts them), one key each, within the pump hands left. §4.2
        /// (APPROX): nAboard × ShipLossShare × pumpShare, pumpShare 1 / idle pumps; ShipLossShare ShipLossShareSink while the
        /// sub sinks or is crushed (the offer's clock then the hull's at most), else the people in the pump's pool / nAboard
        /// (2.22.2 review fix: the pump room's people alone were 0 nearly always, and every pump duty fell to the Rest layer).
        /// </summary>
        private static int PublishPumps(Job job, int left, int aboard, Weights w)
        {
            DamageControl.IdlePumps(idlePumps);
            int n = Math.Min(Math.Min(job.Hands, left), idlePumps.Count);
            float hull = DamageControl.HullClock;
            bool sinking = !float.IsInfinity(hull) && !float.IsNaN(hull);
            for (int i = 0; i < n; i++)
            {
                var pump = idlePumps[i];
                var site = pump.Item.CurrentHull;
                float lives = (sinking ? aboard * w.ShipLossShareSink : DamageControl.PeopleInPool(site)) / idlePumps.Count;
                var stake = new Stake(Layer.Ship, lives, w.LifeQ, w.PumpStart);
                Offer(new WorkKey(WorkKind.DamageDuty, pump.Item.ID, (int)Duty.Pumps * WorkKey.FamilySlots), job, pump.Item, site, $"損管：抽水@{Awareness.RoomName(site)}", stake, false,
                    sinking ? Math.Min(job.Clock, hull) : job.Clock);
            }
            return Math.Max(0, n);
        }

        /// <summary>A pool job's clock is the hull's (the sub sinks or is crushed before the pool fills): a sink clock (§4.2).</summary>
        private static bool HullBinds(float clock)
        {
            float hull = DamageControl.HullClock;
            return !float.IsInfinity(hull) && !float.IsNaN(hull) && clock >= hull;
        }

        /// <summary>A device, oxygen or power job: `hands` keys on the item (the reactor: what the reactor quota leaves after the occupied).</summary>
        private static void PublishItem(Job job, int hands, int aboard, Weights w)
        {
            var item = job.Item;
            if (item == null || item.Removed) { return; }
            bool operate = job.Duty == Duty.Power && item.Condition > 0f;
            // §4.2 (APPROX): oxygen the people on an air clock; other devices Weights.DeviceLives[ThreatKind] per person aboard
            // (2.22.2 review fix: the meltdown, power and pump weights were never read, a reactor about to melt was 0.05 a head).
            float lives = job.Duty == Duty.Air ? DamageControl.PeopleOnAirClock() : DeviceLivesOf(job, item, w) * aboard;
            var stake = new Stake(Layer.Ship, lives, w.LifeQ, operate ? w.DefaultWork : RepairSeconds(item));
            for (int hand = 0; hand < Math.Min(hands, WorkKey.FamilySlots); hand++)
            {
                Offer(new WorkKey(WorkKind.DamageDuty, item.ID, (int)job.Duty * WorkKey.FamilySlots + hand), job, item, item.CurrentHull, $"損管：{Name(job)}", stake, false);
            }
        }

        /// <summary>A device job's lives per person aboard (§4.2 DeviceLives[ThreatKind]): what a fighting gun's power hangs on (2.25.2), meltdown, power, a broken pump, else the generic.</summary>
        private static float DeviceLivesOf(Job job, Item item, Weights w) => PowerFeed.CutsGun(item) ? PowerFeed.GunShare : job.Kind switch
        {
            DamageControl.ThreatKind.Meltdown => w.DeviceLivesMeltdown,
            DamageControl.ThreatKind.Power => w.DeviceLivesPower,
            DamageControl.ThreatKind.Pumps => w.DeviceLivesPumps,
            _ => item.GetComponent<Pump>() != null ? w.DeviceLivesPumps : w.DeviceLives,
        };

        /// <summary>Publishes one duty offer (republished each second, TTL <see cref="DutyTtl"/>); <paramref name="clock"/>: the job's when NaN. Without the alarm one that has no clock may be declined.</summary>
        private static void Offer(WorkKey key, Job job, Entity target, Hull site, string label, Stake stake, bool seal, float clock = float.NaN)
        {
            var offer = new WorkOffer(key, label, "Dispatch", LeaseRules.ClassValue(WorkClass.Ship), clock: DutyClock(float.IsNaN(clock) ? job.Clock : clock), siteHull: site?.ID ?? 0,
                cls: WorkClass.Ship, needs: seal ? WorkNeeds.BothHands | WorkNeeds.Welder : WorkNeeds.None, ttl: DutyTtl, floor: On, stake: stake);
            offered[key] = new BoardDuty { Job = job, Target = target, Site = site, Offer = offer };
            offeredNow.Add(key);
            WorkFeed.Publish(offer);
        }

        /// <summary>Seconds of repair (§4.2, APPROX): the missing condition share times vanilla's mean fix duration (Repairable.FixDurationLowSkill/HighSkill).</summary>
        private static float RepairSeconds(Item item)
        {
            float missing = item.MaxCondition > 0f ? Math.Max(0f, 1f - item.Condition / item.MaxCondition) : 1f;
            float seconds = 0f;
            foreach (var r in item.Repairables) { seconds = Math.Max(seconds, missing * (r.FixDurationLowSkill + r.FixDurationHighSkill) * 0.5f); }
            return seconds;
        }

        /// <summary>The living crew humans aboard our subs (nAboard of §4.2): the board's one count (HazardMap.Aboard).</summary>
        private static int Aboard() => HazardMap.Aboard();

        /// <summary>
        /// The seal duty's key for <paramref name="gap"/>, hand slot <paramref name="hand"/> (the failure memory matches every
        /// slot of the same gap: TaskSpawner's give-ups are noted under slot 0).
        /// </summary>
        internal static WorkKey SealKey(Gap gap, int hand = 0) => new WorkKey(WorkKind.DamageDuty, gap.ID, (int)Duty.Seal * WorkKey.FamilySlots + hand);

        /// <summary>
        /// The duties are the live DamageDuty leases (the board granted them), each mapped onto this second's job. Returns who
        /// does what for the log. 2.22.9 (D-9.1): the 2.20.7 Apply (P2) and the 派工比對 comparison are deleted.
        /// </summary>
        private static Dictionary<object, Job> Apply(double now)
        {
            leased.Clear();
            var given = new Dictionary<object, Job>();
            foreach (var lease in Leases.Table)
            {
                if (lease.Kind != WorkKind.DamageDuty || !lease.Live || lease.Bot == null || !offered.TryGetValue(lease.Key, out var d)) { continue; }
                var job = openJobs.FirstOrDefault(j => Same(j, d.Job) && (d.Job.Duty != Duty.Seal || (j.Gaps != null && d.Target is Gap g && j.Gaps.Contains(g)))) ?? d.Job;
                leased.Add(lease.Bot);
                given[lease.Bot] = job;
                if (duties.TryGetValue(lease.Bot, out var a) && Same(a.Job, job)) { a.Job = job; continue; }
                duties[lease.Bot] = new Assignment { Job = job, Since = now };
            }
            foreach (var c in duties.Keys.Where(c => !leased.Contains(c)).ToList()) { duties.Remove(c); }
            return given;
        }
    }
}
