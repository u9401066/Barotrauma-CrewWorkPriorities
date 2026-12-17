// 2.22.2 (K4, ADDENDUM §3.3): the damage-control duties onto the work board. With <BoardFixes damageboard> and
// <ActuatorFixes damage> on, the dispatch no longer picks: each threat's job becomes `hands` DamageDuty offers (one key each,
// MaxHands 1) with an explicit stake (§4.2, APPROX in its shares), the board solves them, the actuator runs each grant's
// vanilla objective (Dispatch.Actuate.cs), and the old pick still runs (pure) beside it for the 派工比對 counts.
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
    /// <summary>The damage duties on the work board (ADDENDUM §3.3): the offers, the cells, the grants as duties, 派工比對.</summary>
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
        private static readonly Dictionary<WorkKey, BoardDuty> offered = new Dictionary<WorkKey, BoardDuty>();
        /// <summary>The keys published this second.</summary>
        private static readonly HashSet<WorkKey> offeredNow = new HashSet<WorkKey>();
        /// <summary>Scratch: keys to withdraw.</summary>
        private static readonly List<WorkKey> offeredGone = new List<WorkKey>();
        /// <summary>This second's hands (the dispatch's Crew), by bot: the cells read their rules.</summary>
        private static readonly Dictionary<Character, Hand> handOf = new Dictionary<Character, Hand>();
        /// <summary>Scratch: bots holding a duty lease this second.</summary>
        private static readonly HashSet<Character> leased = new HashSet<Character>();
        /// <summary>Scratch: the idle pumps.</summary>
        private static readonly List<Pump> idlePumps = new List<Pump>();
        /// <summary>Someone of the crew is in urgent need this second (medics take no duty).</summary>
        private static bool boardUrgent;
        /// <summary>The last 派工比對 compared (counted on change).</summary>
        private static string lastMatch = "";
        /// <summary>派工比對 this round: the old pick agreed / disagreed with the board's grant.</summary>
        private static int matchSame, matchDiffer;

        /// <summary>
        /// The duties run through the actuator (SPEC M5): the dispatch on, the board on for DamageDuty, and the kind's spec in
        /// force has an Act (&lt;ActuatorFixes damage&gt; on and the kind not fallen back this round).
        /// </summary>
        internal static bool Actuated => On && WorkBoard.IsOn(WorkKind.DamageDuty) && Executor.Spec(WorkKind.DamageDuty).Act != null;

        /// <summary>The board picks who does what (ADDENDUM §3.3): actuated and the board-solved spec in force (&lt;BoardFixes damageboard&gt;).</summary>
        internal static bool BoardDecides => Actuated && Executor.Spec(WorkKind.DamageDuty).Solver == KindSolver.Board;

        /// <summary>
        /// SPEC M5: the dispatch picks (ClaimBook), the actuator runs the duty's own vanilla objective. In force while
        /// &lt;ActuatorFixes damage&gt; is on and &lt;BoardFixes damageboard&gt; off; the reactor's controls stay the old path (Act null).
        /// </summary>
        internal static KindSpec ActuatedSpec() => new KindSpec(WorkKind.DamageDuty)
        {
            SharedObjective = true,
            ParkCap = false,
            When = () => Fixes.ActuatorDamage.On && !Fixes.DamageBoard.On && !Actuator.FellBackFor(WorkKind.DamageDuty),
            Act = Actuate,
            Band = Band,
        };

        /// <summary>ADDENDUM §3.3: the board-solved DamageDuty spec, in force while both &lt;BoardFixes damageboard&gt; and &lt;ActuatorFixes damage&gt; are on.</summary>
        internal static KindSpec BoardSpec() => new KindSpec(WorkKind.DamageDuty)
        {
            Solver = KindSolver.Board,
            SharedObjective = true,
            ParkCap = false,
            When = () => Fixes.DamageBoard.On && Fixes.ActuatorDamage.On && !Actuator.FellBackFor(WorkKind.DamageDuty),
            NeedOf = NeedOf,
            Appraise = Appraise,
            Cost = Cost,
            Act = Actuate,
            Band = Band,
            Present = PresentOnBoard,
        };

        /// <summary>An actuated duty's objective ranks at the duty priority (as 2.22.1 raised the loop); one the actuator didn't start keeps the rules' value.</summary>
        private static float Band(BoardLease lease, AIObjective objective, float ruled) =>
            Actuator.Of(lease) == null || Casualty.Defers(lease.Bot, objective) ? ruled : Math.Max(ruled, DutyPriority);

        /// <summary>The roster's part of the free test: as the dispatch's (DutyNeed), at the offer's room.</summary>
        private static FreeNeed NeedOf(WorkOffer offer) =>
            new FreeNeed(WorkKind.DamageDuty, WorkClass.Ship, float.NaN, Leases.HullOf(offer.SiteHull), DutyNeed.Flags, DutyNeed.Claims);

        /// <summary>Presence: the actuator's run (its watch ends it), else the duty's old objective in the bot's list (the reactor's controls).</summary>
        private static bool PresentOnBoard(BoardLease lease)
        {
            if (lease?.Bot == null) { return false; }
            if (Actuator.Of(lease) != null) { return true; }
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
        /// The board's cell for a bot and a duty offer (K2 reads it): not a hand now (CanTake), a medic while someone is in urgent
        /// need, not qualified (Qualifies: welder, allotment, tether, skill, the designated reactor hand), the failure memory,
        /// or the feasibility statics → blocked; else the chart's walk and the route's risk (HazardMap).
        /// </summary>
        internal static Appraisal Appraise(Character bot, WorkOffer offer)
        {
            if (bot == null || !offered.TryGetValue(offer.Key, out var d)) { return Appraisal.Blocked("工作撤回了"); }
            if (!handOf.TryGetValue(bot, out var hand)) { return Appraisal.Blocked("現在不能派損管"); }
            if (boardUrgent && hand.Medic) { return Appraisal.Blocked("有人急需治療（醫護先顧傷患）"); }
            if (!Qualifies(hand, d.Job)) { return Appraisal.Blocked(d.Job.Duty == Duty.Seal ? "不能焊這裡" : "修不了這個"); }
            string why = FailMemory.Holds(bot, offer.Key, Timing.TotalTime) ?? Denied(bot, d);
            if (why != null) { return Appraisal.Blocked(why); }
            // 2.22.2 review fix (A7): running for Life and Ship duties; the hard rules block as in the board's shared appraisal.
            bool running = d.Offer.Stake.Layer != Layer.Rest, exact = false;
            float seconds = d.Site != null ? HullChart.Seconds(bot, d.Site, running, out exact) : 0f;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) { return Appraisal.Blocked("走不到"); }
            var parts = HazardMap.Appraise(bot, d.Site?.ID ?? 0, d.Offer.Stake.WorkSeconds, running, fireWork: false, out string block);
            if (block != null) { return Appraisal.Blocked(block); }
            return new Appraisal(Math.Max(0f, seconds), exact, Combine(parts), parts, 0f, 0f);
        }

        /// <summary>
        /// The neutral cost in seconds (the bid with &lt;BoardFixes lives&gt; off; on, the board's cells read the stakes and Appraise): the walk, the work (a seal by the bot's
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

        /// <summary>The feasibility statics for the duty's target (called, never copied); null: allowed.</summary>
        private static string Denied(Character bot, BoardDuty d)
        {
            switch (d.Target)
            {
                case Gap gap:
                    if (gap.Removed || gap.Open <= 0f) { return "破洞已經補好"; }
                    if (WeldReach.Holds(gap)) { return "要從外面焊"; }
                    return TaskSpawner.LeakDenied(bot, gap) ?? (!gap.IsRoomToRoom && StayInside.Holds is string stay ? stay : null);
                case Item item when item.GetComponent<Pump>() != null:
                    // Ref R3: vanilla's AIObjectiveOperateItem.GetPriority is 0 for an item in another sub (non-order).
                    return item.Submarine != bot.Submarine ? "泵浦在另一艘船上" : null;
                case Item item:
                    return d.Job.Duty == Duty.Power && item.Condition > 0f ? null : RepairRules.Denied(bot, item, quiet: true);
            }
            return null;
        }

        /// <summary>
        /// Once a second after the plan (board mode): every threat's job as `hands` offers, each with its stake; the keys no
        /// longer published are withdrawn (a key a lease still holds stays known until the lease ends).
        /// </summary>
        private static void Publish()
        {
            offeredNow.Clear();
            if (Config.IsAuthority && BoardDecides)
            {
                var w = Weights.Default;
                int aboard = Aboard();
                int pumps = 0;
                foreach (var job in openJobs)
                {
                    if (job.Hands <= 0) { continue; }
                    switch (job.Duty)
                    {
                        case Duty.Seal: PublishSeal(job, aboard, w); break;
                        case Duty.Pumps: pumps += PublishPumps(job, Settings.PumpHands - pumps, w); break;
                        case Duty.Power: PublishItem(job, Math.Min(job.Hands, Settings.ReactorHands - openOccupied), aboard, w); break;
                        default: PublishItem(job, job.Hands, aboard, w); break;
                    }
                }
            }
            offeredGone.Clear();
            foreach (var key in offered.Keys)
            {
                if (!offeredNow.Contains(key)) { offeredGone.Add(key); }
            }
            foreach (var key in offeredGone)
            {
                if (Leases.Holder(key) is BoardLease l && l.Live && BoardDecides) { continue; }
                WorkFeed.Resolve(key, WorkOutcome.Gone, "破洞補好了，或威脅沒了");
                offered.Remove(key);
            }
        }

        /// <summary>A seal job: its hands spread over its breaches in reach (an outside or foam verdict keeps the Errand), one key per gap and hand.</summary>
        private static void PublishSeal(Job job, int aboard, Weights w)
        {
            var gaps = (job.Gaps ?? DamageControl.KnownBreaches).Where(g => !g.Removed && g.Open > 0f && !WeldReach.Holds(g)).ToList();
            if (gaps.Count == 0) { return; }
            int hands = Math.Min(job.Hands, gaps.Count * WorkKey.FamilySlots);
            for (int i = 0; i < hands; i++)
            {
                var gap = gaps[i % gaps.Count];
                int hand = i / gaps.Count;
                var site = gap.linkedTo.OfType<Hull>().FirstOrDefault();
                int onGap = (hands - (i % gaps.Count) + gaps.Count - 1) / gaps.Count;
                // §4.2 (APPROX): a sink or crush clock threatens everyone aboard, a room-only flood the people in its rooms; this gap's share of the inflow, split over its hands.
                float lives = (job.Kind == DamageControl.ThreatKind.Pool ? DamageControl.PeopleInPool(site) : aboard * w.ShipLossShareSink) * DamageControl.GapShare(gap) / Math.Max(1, onGap);
                float d = gap.Open * WeldSeconds;
                var stake = new Stake(Layer.Ship, lives, w.LifeQ, d, uses: new StockUse(new StockId(StockKind.WeldFuel), d));
                Offer(new WorkKey(WorkKind.DamageDuty, gap.ID, (int)Duty.Seal * WorkKey.FamilySlots + hand), job, gap, site, $"損管：封破洞@{Awareness.RoomName(site)}", stake, true);
            }
        }

        /// <summary>The pump job: the idle pumps (as the pump threat counts them), one key each, within the pump hands left.</summary>
        private static int PublishPumps(Job job, int left, Weights w)
        {
            DamageControl.IdlePumps(idlePumps);
            int n = Math.Min(Math.Min(job.Hands, left), idlePumps.Count);
            for (int i = 0; i < n; i++)
            {
                var pump = idlePumps[i];
                var site = pump.Item.CurrentHull;
                // §4.2 (APPROX): the people the flood threatens, shared by the idle pumps.
                var stake = new Stake(Layer.Ship, (float)DamageControl.PeopleInPool(site) / idlePumps.Count, w.LifeQ, w.PumpStart);
                Offer(new WorkKey(WorkKind.DamageDuty, pump.Item.ID, (int)Duty.Pumps * WorkKey.FamilySlots), job, pump.Item, site, $"損管：抽水@{Awareness.RoomName(site)}", stake, false);
            }
            return Math.Max(0, n);
        }

        /// <summary>A device, oxygen or power job: `hands` keys on the item (the reactor: what the reactor quota leaves after the occupied).</summary>
        private static void PublishItem(Job job, int hands, int aboard, Weights w)
        {
            var item = job.Item;
            if (item == null || item.Removed) { return; }
            bool operate = job.Duty == Duty.Power && item.Condition > 0f;
            // §4.2 (APPROX): oxygen the people on an air clock; other devices Weights.DeviceLives per person aboard.
            float lives = job.Duty == Duty.Air ? DamageControl.PeopleOnAirClock() : w.DeviceLives * aboard;
            var stake = new Stake(Layer.Ship, lives, w.LifeQ, operate ? w.DefaultWork : RepairSeconds(item));
            for (int hand = 0; hand < Math.Min(hands, WorkKey.FamilySlots); hand++)
            {
                Offer(new WorkKey(WorkKind.DamageDuty, item.ID, (int)job.Duty * WorkKey.FamilySlots + hand), job, item, item.CurrentHull, $"損管：{Name(job)}", stake, false);
            }
        }

        /// <summary>Publishes one duty offer (republished each second, TTL <see cref="DutyTtl"/>).</summary>
        private static void Offer(WorkKey key, Job job, Entity target, Hull site, string label, Stake stake, bool seal)
        {
            bool real = Fixes.RealClocks.On;
            var offer = new WorkOffer(key, label, "Dispatch", LeaseRules.ClassValue(WorkClass.Ship), clock: DutyClock(job.Clock, real), siteHull: site?.ID ?? 0,
                cls: WorkClass.Ship, needs: seal ? WorkNeeds.BothHands | WorkNeeds.Welder : WorkNeeds.None, ttl: DutyTtl, floor: real, stake: stake);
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

        /// <summary>The living humans aboard our subs (nAboard of §4.2).</summary>
        private static int Aboard()
        {
            int n = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsDead && c.IsHuman && Sides.IsCrew(c) && WorldState.IsCrewSub(c.Submarine)) { n++; }
            }
            return n;
        }

        /// <summary>
        /// Board mode: the duties are the live DamageDuty leases (the board granted them), each mapped onto this second's job;
        /// the old pick (<paramref name="plan"/>) is compared with them (派工比對). Returns who does what for the log.
        /// Off: the 2.20.7 Apply.
        /// </summary>
        private static Dictionary<object, Job> Apply(Dictionary<object, Job> plan, double now)
        {
            if (!BoardDecides)
            {
                foreach (var c in duties.Keys.Where(c => !plan.ContainsKey(c)).ToList()) { duties.Remove(c); }
                foreach (var pair in plan)
                {
                    var c = (Character)pair.Key;
                    if (duties.TryGetValue(c, out var a) && Same(a.Job, pair.Value)) { a.Job = pair.Value; continue; }
                    duties[c] = new Assignment { Job = pair.Value, Since = now };
                }
                return plan;
            }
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
            Compare(plan, given);
            return given;
        }

        /// <summary>派工比對: the old pick against the board's grants, counted when either changes; a difference is a Detail line.</summary>
        private static void Compare(Dictionary<object, Job> plan, Dictionary<object, Job> given)
        {
            string Text(Dictionary<object, Job> m) => string.Join("、", m.OrderBy(p => ((Character)p.Key).ID).Select(p => $"{((Character)p.Key).Name}→{Name(p.Value)}"));
            string old = Text(plan), now = Text(given);
            string key = old + "|" + now;
            if (key == lastMatch) { return; }
            lastMatch = key;
            bool same = plan.Count == given.Count && plan.All(p => given.TryGetValue(p.Key, out var j) && Same(j, p.Value));
            if (same) { matchSame++; } else { matchDiffer++; }
            Audit.Count(Audit.Mechanism.Dispatch, same ? "派工比對：一致" : "派工比對：不一致");
            if (!same) { Log.Detail(LogArea.Damage, () => $"[CWP 損管] 派工比對：舊派法 {(old.Length > 0 ? old : "無")}；工作板 {(now.Length > 0 ? now : "無")}"); }
        }

        /// <summary>For the round report and the live check: 派工比對 (old pick against the board) this round.</summary>
        internal static (int Same, int Differ) Matches => (matchSame, matchDiffer);

        /// <summary>
        /// ADDENDUM §25 item 5: a hand of this second without a duty although a duty was open for it (board mode: an unheld offer
        /// whose board cell is feasible and worth more than idling, or without a cell one it appraises feasible; else a job with
        /// hands left that it qualifies for); null: nobody. Read at a flooding loss.
        /// </summary>
        internal static Character Unsent()
        {
            if (!On) { return null; }
            foreach (var pair in handOf)
            {
                if (duties.ContainsKey(pair.Key) || (boardUrgent && pair.Value.Medic)) { continue; }
                if (BoardDecides)
                {
                    foreach (var o in offered)
                    {
                        if (Leases.Holder(o.Key) != null) { continue; }
                        // 2.22.2 review fix: the board's own cell when it has one (its risk cap, its value against idle), else the appraisal.
                        if (WorkBoard.LastCells.TryGetValue((pair.Key.ID, o.Key), out var cell))
                        {
                            if (cell.Block == null && cell.Total > 0f) { return pair.Key; }
                            continue;
                        }
                        if (Appraise(pair.Key, o.Value.Offer).Feasible) { return pair.Key; }
                    }
                    continue;
                }
                foreach (var job in openJobs)
                {
                    if (job.Hands > 0 && Qualifies(pair.Value, job) && !duties.Values.Any(a => Same(a.Job, job))) { return pair.Key; }
                }
            }
            return null;
        }

        /// <summary>The published duty offers (the live check compares each DamageDuty lease with them).</summary>
        internal static bool IsBoardOffer(WorkKey key) => offered.ContainsKey(key);

        /// <summary>Forgets the board's offers and counts (round start); withdraws nothing (the feed is reset with the round).</summary>
        private static void ResetBoard()
        {
            offered.Clear();
            offeredNow.Clear();
            handOf.Clear();
            leased.Clear();
            boardUrgent = false;
            lastMatch = "";
            matchSame = matchDiffer = 0;
            ResetActuate();
        }
    }
}
