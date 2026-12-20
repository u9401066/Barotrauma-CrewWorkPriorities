// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, §3.2, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second
// as a board-job source (its own try and perf slot). Every empties trip is one job (ErrandSource.EmptiesTrip 27, Target the
// item, Rest at <Empties priority>, class Upkeep as 2.21's Errand lease; its lives are the ledger's GapLives of the kind as
// Prevented, and a need the ledger drives with a Life countdown makes it a Ship offer with those lives). The routine, the
// pocket hand-off (Stow), the made-item collection and the lent-item return still find the work and plan it for a bot
// (PickBot only names the bot the plan is made for); with <BoardFixes jobswave2> on that is a want the board grants (a
// pocket item pinned to its holder: only it can take it out of its own pockets), off the old pick runs it through
// BoardJobs.Legacy. The ledger's Refill and Recycle needs (StockLedger.Needs, §3.2) are read every 10 s: a remedy naming an
// empty item (its entity id) becomes a want; a need naming none brings the routine's next round forward. The trip itself,
// the safe scrap rules and the judging are 2.22.6's (Empties.Trips.cs, Empties.Safe.cs).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): empties trips, refills and recycling as wave-2 board jobs.</summary>
    internal static partial class Empties
    {
        /// <summary>The board's source number of the empties trips (ErrandSource.EmptiesTrip).</summary>
        private const int JobSource = (int)ErrandSource.EmptiesTrip;
        /// <summary>2.22.8 (W5): the board key of <paramref name="item"/>'s job (the failure memory's notes; ChoreOffer's key).</summary>
        private static WorkKey JobKey(Item item) => new WorkKey(WorkKind.Job, item.ID, JobSource);
        /// <summary>The report group (the round line 雜務's 空罐).</summary>
        private const string Group = "空罐";
        /// <summary>A routine want nobody took within this long is left for the next round (the routine goes on).</summary>
        private const double RoutineWantFor = 10.0;
        /// <summary>A hand-off or ledger want nobody took within this long is dropped (the hand-off comes again).</summary>
        private const double WantFor = 30.0;
        /// <summary>How often the ledger's Refill and Recycle needs are read.</summary>
        private const double LedgerEvery = 10.0;

        /// <summary>One item's job, the plan it was wanted with and for whom.</summary>
        private sealed class EmptyJob
        {
            /// <summary>The item.</summary>
            public Item Item;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public Func<BoardLease, string> Abort;
            /// <summary>The plan of the want (made for <see cref="PlanBot"/>).</summary>
            public Plan Plan;
            /// <summary>Where the item was found.</summary>
            public Source From;
            /// <summary>The routine's (one crew-wide at a time).</summary>
            public bool Routine;
            /// <summary>The bot the plan was made for.</summary>
            public Character PlanBot;
            /// <summary>Only this bot may take it (its own pocket; 0: open).</summary>
            public int Pin;
            /// <summary>When it was wanted (0: not wanted).</summary>
            public double WantAt;
            /// <summary>The ledger's need is driven by a Life countdown (a Ship offer).</summary>
            public bool Life;
        }

        /// <summary>The jobs made so far by item id.</summary>
        private static readonly BoardJobs.JobCache<EmptyJob> emptyJobs = new BoardJobs.JobCache<EmptyJob>();
        /// <summary>The wants on the board now (reused).</summary>
        private static readonly List<EmptyJob> wants = new List<EmptyJob>();
        /// <summary>The ledger's needs (reused).</summary>
        private static readonly List<Need> ledgerNeeds = new List<Need>();
        /// <summary>When the ledger is read next.</summary>
        private static double nextLedger;

        /// <summary>Round start: no job, no want.</summary>
        private static void ResetJobs()
        {
            emptyJobs.Clear();
            wants.Clear();
            nextLedger = 0;
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and &lt;Empties enabled&gt;): the ledger's needs (every
        /// 10 s), then the wants still fresh as board jobs; the routine's only while no routine trip runs. No allocation once
        /// an item's job exists.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || Submarine.MainSub == null) { return; }
            emptyJobs.Trim(now);
            if (!Peace()) { return; }
            if (now >= nextLedger)
            {
                nextLedger = now + LedgerEvery;
                ReadLedger(RemedyKind.Refill, now);
                ReadLedger(RemedyKind.Recycle, now);
            }
            // 2.22.7 review (ledger-7): the ledger's lives are shared by this publish's empties, one missing unit each.
            StockLedger.BeginSpend();
            for (int i = wants.Count - 1; i >= 0; i--)
            {
                var w = wants[i];
                if (!Fresh(w, now))
                {
                    wants.RemoveAt(i);
                    if (w.Routine && w.WantAt > 0 && pass != null) { pass.Leave("沒有空著的人"); }
                    w.WantAt = 0;
                    continue;
                }
                if (w.Routine && routineTrip != null) { continue; }
                w.Job.Offer = OfferOf(w);
                BoardJobs.Publish(w.Job);
            }
        }

        /// <summary>The want's offer: Rest at &lt;Empties priority&gt; with the ledger's lives prevented, or Ship for a Life need.</summary>
        private static WorkOffer OfferOf(EmptyJob w)
        {
            var item = w.Item;
            var hull = item.CurrentHull ?? item.Container?.CurrentHull ?? (item.GetRootInventoryOwner() as Character)?.CurrentHull;
            float lives = StockLedger.SpendGapLives(item.Prefab);
            return BoardJobs.ChoreOffer(item.ID, JobSource, w.Job.Offer.Label ?? $"空罐：{item.Name}", "Empties", Settings.Priority, WorkClass.Upkeep, hull, pinnedTo: w.Pin,
                prevented: lives, ship: w.Life && lives > 0f);
        }

        /// <summary>The want is still to do: fresh, the item there, not waiting, no trip with it under way.</summary>
        private static bool Fresh(EmptyJob w, double now)
        {
            if (w.WantAt <= 0 || now - w.WantAt > (w.Routine ? RoutineWantFor : WantFor) || w.Item.Removed || Skipped(w.Item, now)) { return false; }
            if (w.Pin != 0 && !(w.Item.GetRootInventoryOwner() is Character holder && holder.ID == w.Pin)) { return false; }
            return !TripWith(w.Item);
        }

        /// <summary>A routine want waits for the board's grant (the routine's next step waits with it).</summary>
        private static bool RoutineWaiting(double now)
        {
            if (!BoardJobs.Wave2) { return false; }
            foreach (var w in wants)
            {
                if (w.Routine && Fresh(w, now)) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The trip a plan names (2.22.6's call sites): with &lt;BoardFixes jobswave2&gt; on, the item's want (pinned to its holder
        /// for its own pocket), true; off, the old pick through BoardJobs.Legacy (true: it started).
        /// </summary>
        private static bool StartTrip(Character bot, Item item, Plan plan, Source from, bool routine)
        {
            var w = StateOf(item);
            w.Plan = plan;
            w.From = from;
            w.Routine = routine;
            w.PlanBot = bot;
            w.Life = false;
            w.Pin = from == Source.Pocket && item.GetRootInventoryOwner() == bot ? bot.ID : 0;
            if (!BoardJobs.Wave2)
            {
                // Fresh for the adapter's Wanted while it starts, then no want is left behind (nothing is published off the board).
                w.WantAt = Timing.TotalTime;
                bool started = BoardJobs.Legacy(w.Job, () => bot); // R36 kept jobswave2 2.22.10
                w.WantAt = 0;
                return started;
            }
            if (w.WantAt <= 0) { wants.Add(w); }
            w.WantAt = Timing.TotalTime;
            return true;
        }

        /// <summary>The item's job and state (made once per item).</summary>
        private static EmptyJob StateOf(Item item)
        {
            if (emptyJobs.TryGet(item.ID, out _, out var w)) { return w; }
            w = new EmptyJob { Item = item };
            var state = w;
            w.Abort = lease => TripAbort(state);
            w.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(item.ID, JobSource, $"空罐：{item.Name}", "Empties", Settings.Priority, WorkClass.Upkeep, item.CurrentHull),
                ClaimWhenLegacy = true,
                Appraise = (bot, offer) => Appraise(bot, state),
                ActFor = bot => ActFor(bot, state),
                Wanted = () => Settings.Enabled && (TripWith(state.Item) || (Peace() && Fresh(state, Timing.TotalTime))),
                Closed = (bot, cause, why) => TripEnded(bot, state, cause, why),
                Group = Group,
            };
            emptyJobs.Add(item.ID, w.Job, w);
            return w;
        }

        /// <summary>A trip with the item is under way.</summary>
        private static bool TripWith(Item item)
        {
            for (int i = 0; i < tripJobs.Count; i++)
            {
                if (tripJobs[i].Job.State is Trip t && t.Item == item) { return true; }
            }
            return false;
        }

        /// <summary>2.22.9 (K4, D-7.2): the bot's trip under way (null: none), from the jobs carrying one.</summary>
        private static Trip TripOf(Character bot)
        {
            for (int i = 0; i < tripJobs.Count; i++)
            {
                if (tripJobs[i].Job.State is Trip t && t.Bot == bot) { return t; }
            }
            return null;
        }

        /// <summary>One bot's cell: its own pocket item only, a bot that fits (the site's own conditions), then the walk.</summary>
        private static Appraisal Appraise(Character bot, EmptyJob w)
        {
            if (w.Pin != 0 && bot.ID != w.Pin) { return Appraisal.Blocked("只給帶著的人"); }
            // Its own run's bot (a trip of its own is no bar to the trip it is on).
            bool mine = w.Job.State is Trip t && t.Bot == bot;
            if (!mine && !Fits(bot, w.Item)) { return Appraisal.Blocked("手上或身上不方便"); }
            var item = w.Item;
            var hull = item.CurrentHull ?? item.Container?.CurrentHull ?? (item.GetRootInventoryOwner() as Character)?.CurrentHull;
            return BoardJobs.ChoreAppraisal(bot, hull, Weights.Default.DefaultWork, WorkClass.Upkeep, item.ID);
        }

        /// <summary>
        /// The grant (or the old pick): the plan for this bot (the want's own when it was made for it; else made again: the way
        /// back, the made item's cabinet, or the item's plan), the station's gate, then 2.22.6's trip. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, EmptyJob w)
        {
            var item = w.Item;
            if (bot == null || item.Removed || TripOf(bot) != null || TripWith(item) || (w.Routine && routineTrip != null) || !Peace()) { return null; }
            if (w.Pin != 0 && bot.ID != w.Pin) { return null; }
            var plan = w.PlanBot == bot ? w.Plan : PlanAgain(bot, w);
            if (plan == null || plan.Exit is Exit.None or Exit.Storage || GateRefuses(bot, plan) != null) { return null; }
            var act = TripFor(bot, w, plan);
            if (act == null) { return null; }
            w.WantAt = 0;
            wants.Remove(w);
            return act;
        }

        /// <summary>The want's plan made again for another bot than the one it was made for (null: none for it).</summary>
        private static Plan PlanAgain(Character bot, EmptyJob w)
        {
            var item = w.Item;
            switch (w.Plan?.Exit)
            {
                case Exit.Back:
                    var back = BackHome(item, bot, out _);
                    return back == null ? null : new Plan { Exit = Exit.Back, To = back };
                case Exit.Home when w.From == Source.Cabinet && w.Plan.Why == "回收好的":
                    var home = Storage.HomeFor(item, bot);
                    return home == null ? null : new Plan { Exit = Exit.Home, To = home, Why = "回收好的" };
                default:
                    var kind = Classify(item);
                    return kind == EmptyKind.Keep ? null : PlanFor(item, bot, w.From, kind);
            }
        }

        /// <summary>
        /// The ledger's needs whose first remedy is <paramref name="kind"/>: a remedy naming an empty item (its entity id) is
        /// wanted (planned for the bot PickBot names); a need naming none brings the routine's next round forward.
        /// </summary>
        private static void ReadLedger(RemedyKind kind, double now)
        {
            if (StockLedger.Needs(kind, ledgerNeeds) == 0) { return; }
            foreach (var need in ledgerNeeds)
            {
                bool named = false;
                foreach (var r in need.Remedies)
                {
                    if (r.Kind != kind || r.Target <= 0 || r.Target > ushort.MaxValue) { continue; }
                    if (Entity.FindEntityByID((ushort)r.Target) is not Item item || item.Removed) { continue; }
                    named = true;
                    LedgerWant(item, need.Driver.Class == WorkClass.Life, now);
                }
                if (!named) { nextRun = Math.Min(nextRun, now + FirstRun); }
            }
        }

        /// <summary>One empty the ledger names: wanted like the routine's (its plan, the station's gate), unless it waits or is busy.</summary>
        private static void LedgerWant(Item item, bool life, double now)
        {
            if (Skipped(item, now) || TripWith(item) || (emptyJobs.TryGet(item.ID, out _, out var known) && known.WantAt > 0)) { return; }
            var kind = Classify(item);
            if (kind == EmptyKind.Keep || Busy(item)) { return; }
            var from = item.GetRootInventoryOwner() is Character ? Source.Pocket : item.ParentInventory == null ? Source.Floor : Source.Cabinet;
            var bot = from == Source.Pocket ? item.GetRootInventoryOwner() as Character : PickBot(item, null);
            if (bot == null || !bot.IsBot) { return; }
            var plan = PlanFor(item, bot, from, kind);
            if (plan.Exit is Exit.None or Exit.Storage || GateRefuses(bot, plan) != null) { return; }
            StartTrip(bot, item, plan, from, routine: false);
            StateOf(item).Life = life;
        }
    }
}
