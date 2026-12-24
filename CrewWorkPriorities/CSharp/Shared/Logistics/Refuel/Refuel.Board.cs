// 2.22.7 (K4, SPEC-2.22.7 §3.7 W1): refuelling as wave-2 board jobs (ErrandSource.Refuel, 16). Tend still decides what is
// due (the "worth it" rules, the life-support priority and the station gate are unchanged); with the board on it offers
// the machine (Offer) instead of picking a bot, and the board's grant runs the old Start for the granted bot (the lease is
// the claim). Life when the swap is life-critical (people's air with a clock: Refuel.Rules.Critical), else Upkeep with the
// feature's own priority as Rest points. A grant's lease lasts until the spent unit is stowed (the bound AIObjectiveRefuel).
// Wiring (C0, integrator): App/BoardKinds.Logistics calls Publish once a second in its own try and perf slot.
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K4): refuelling as wave-2 board jobs.</summary>
    internal static partial class Refuel
    {
        /// <summary>The report's group of the refuel jobs.</summary>
        private const string BoardGroup = "換燃料";

        /// <summary>A machine's due state as offered on the board (one per machine, reused).</summary>
        private sealed class Offered
        {
            /// <summary>Its swap is life-critical (people's air).</summary>
            public bool Critical;
            /// <summary>A top-up before leaving home (not due yet).</summary>
            public bool TopUp;
            /// <summary>The swap's vanilla priority (the old ladder: life-critical, top-up, ordinary).</summary>
            public float Priority;
            /// <summary>How full it is (%).</summary>
            public float Level;
            /// <summary>Seconds until it is empty (infinite: no burn measured).</summary>
            public float Left;
            /// <summary>What is in it, in words (the log line).</summary>
            public string What;
            /// <summary>The draw the spare may come from.</summary>
            public DrawNeed Need;
            /// <summary>The best spare for any bot (the appraisal's pickup; the grant picks the bot's own).</summary>
            public Item Spare;
            /// <summary>When it was first offered in this run of seconds (a life-critical swap nobody takes is said on the radio).</summary>
            public double Since = double.NaN;
            /// <summary>When it was last offered.</summary>
            public double Seen = double.NegativeInfinity;
            /// <summary>The offer's label (made once).</summary>
            public string Label;
        }

        /// <summary>Refuelling runs on the board (<see cref="ChoreBoard.On"/>).</summary>
        private static bool BoardOn => ChoreBoard.On;

        /// <summary>
        /// Tend's board branch: the machine is due and offered (no bot is picked here). No spare anywhere: the same "none"
        /// note and radio line as the old pick, and the same short wait before it is looked at again.
        /// </summary>
        private static void Offer(Machine machine, State state, float priority, bool topUp, string what, double now)
        {
            var d = machine.Due;
            d.Critical = state.Critical;
            d.TopUp = topUp;
            d.Priority = priority;
            d.Level = state.Level;
            d.Left = state.Left;
            d.What = what;
            d.Need = NeedOf(state.Critical);
            d.Spare = PickSpare(machine, null, state.Level, d.Need, now, topUp);
            if (d.Spare == null)
            {
                Note(machine, $"{SpareWhere(machine, d.Need)}都沒有能換的（{WorthText(machine, state.Level, topUp)}）", d.Critical, topUp);
                if (d.Critical) { SayNoSwap(machine, what, true); }
                machine.CooldownUntil = now + (d.Critical ? CriticalCooldown : FailCooldown);
                d.Since = double.NaN;
                return;
            }
            if (double.IsNaN(d.Since) || now - d.Seen > 2 * UpdateInterval) { d.Since = now; }
            d.Seen = now;
            machine.Offering = true;
            // Nobody took a life-critical swap for a while (everyone under an order or on more urgent work): said as the old pick did.
            if (d.Critical && now - d.Since >= CriticalPreempt)
            {
                Note(machine, NoHandNote, true, topUp);
                SayNoSwap(machine, what, false);
            }
        }

        /// <summary>The machine's "can't" line, logged once until it changes (the old pick's wording).</summary>
        private static void Note(Machine machine, string why, bool critical, bool topUp)
        {
            if (machine.Note == why) { return; }
            machine.Note = why;
            Log(machine.Place, $"{Label(machine.Item)} {machine.Due.What}{(topUp ? $"，離家前想補到 {Leave(machine):0}% 以上" : "")}，{why}{(critical ? "（維生，稍後再試）" : "（稍後再試）")}",
                topUp ? Color.LightGray : Color.Orange);
        }

        /// <summary>
        /// Once a second (BoardJobs.Sources): the machines Tend offered this second, the life-critical ones first, at most
        /// <see cref="ChoreBoard.Cap"/>. One BoardJob per machine, made once and republished (no allocation a second).
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardOn || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority) { return; }
            int n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var machine in machines)
                {
                    if (!machine.Offering || machine.Due.Critical != (pass == 0) || TripOf(machine) != null) { continue; }
                    if (n >= ChoreBoard.Cap) { return; }
                    var job = JobFor(machine);
                    job.Offer = OfferFor(machine, machine.Due.Critical, machine.Due.Priority);
                    if (BoardJobs.Publish(job)) { n++; }
                }
            }
        }

        /// <summary>The machine's board job (made once: its delegates capture the machine).</summary>
        private static BoardJob JobFor(Machine machine) => machine.Job ??= new BoardJob
        {
            Appraise = (bot, offer) => Appraise(machine, bot),
            Can = bot => machine.Item.IsInteractable(bot) && machine.Item.HasAccess(bot),
            Act = lease => Act(machine, lease),
            Wanted = () => Wanted(machine),
            Ended = (lease, end, why) => Ended(machine, lease, end, why),
            Group = BoardGroup,
            Closed = ChoreBoard.Counted, // 2.22.7 merge: a wave-2 job (capped, counted in 雜務, end refined)
            Hand = machine.Place == HomePlace.Station ? HandOf(machine) : null, // 2.26.2: the station's own people first (Refuel.Hands.cs)
        };

        /// <summary>
        /// The machine's offer: life-critical → Life class and stake with its clock (the air's seconds left) and the floor (no
        /// mind declines it); otherwise Upkeep with the old priority as Rest points. A station machine is far work.
        /// </summary>
        private static WorkOffer OfferFor(Machine machine, bool critical, float priority)
        {
            var key = new WorkKey(WorkKind.Job, machine.Item.ID, (int)ErrandSource.Refuel);
            int site = machine.Item.CurrentHull?.ID ?? 0;
            var needs = machine.Place == HomePlace.Station ? WorkNeeds.Far : WorkNeeds.None;
            string label = machine.Due.Label ??= $"{PlaceWord(machine.Place)}換燃料：{machine.Item.Name}";
            if (critical)
            {
                float left = machine.Due.Left;
                float clock = float.IsInfinity(left) || float.IsNaN(left) ? float.PositiveInfinity : System.Math.Max(1f, left);
                return new WorkOffer(key, label, "Refuel", LeaseRules.ClassValue(WorkClass.Life), clock, site, WorkClass.Life, needs, ttl: 3f, floor: true,
                    stake: ChoreBoard.Life());
            }
            return new WorkOffer(key, label, "Refuel", LeaseRules.ClassValue(WorkClass.Upkeep), siteHull: site, cls: WorkClass.Upkeep, needs: needs, ttl: 3f,
                stake: ChoreBoard.Rest(priority));
        }

        /// <summary>
        /// The old pick's test as an appraisal (its walk and gate rules; the board's own rules cover orders, other work and
        /// players): able, not hurt, may go to the machine's place, can use the machine, not changing into a diving suit, let
        /// through by the station gate. Seconds: the walk to the best spare (the one any bot would take) and on to the machine.
        /// </summary>
        private static Appraisal Appraise(Machine machine, Character bot)
        {
            if (!ChoreBoard.Able(bot) || Casualty.IsWounded(bot)) { return Appraisal.Blocked("不能去"); }
            var d = machine.Due;
            var item = machine.Item;
            var sub = machine.Sub;
            var held = TripOf(machine);
            if (held != null && held.Bot != bot) { return Appraisal.Blocked("別人在換"); }
            if (!MayGo(HomeScope.Available(bot), bot.Submarine == sub, bot.Submarine != null && sub != null && bot.Submarine.IsConnectedTo(sub))) { return Appraisal.Blocked("過不去"); }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot)) { return Appraisal.Blocked("用不了這台機器"); }
            if (Executor.Trips.Active(ManagerOf(bot), out var busy) != null && busy.Kind == GearKind.Dive) { return Appraisal.Blocked("在換潛水裝備"); }
            if (HomeScope.WhyNotAt(bot, sub, HomeWork.Refuel, d.Critical || (d.TopUp && HomeScope.Recall) || PowerDrawDue(machine, d.TopUp, GameClock.Now), quiet: true) is string why) { return Appraisal.Blocked(why); }
            var spare = held?.Objective.Spare ?? d.Spare;
            var cls = d.Critical ? WorkClass.Life : WorkClass.Upkeep;
            if (spare == null || spare.Removed) { return Appraisal.Blocked("沒有能換的"); }
            // 2.22.8 (K3, W5): the offer's spare is one this bot couldn't get lately: priced on the bot's own pick (the grant's), else blocked.
            // 2.25.0: or one in a cabinet it can't open (the grant came back empty, and two of those rested the whole job).
            if (held == null && (FailMemory.IsHeld(bot, SpareKey(spare), GameClock.Now) || (!spare.IsOwnedBy(bot) && !MayTake(spare, bot))))
            {
                spare = PickSpare(machine, bot, d.Level, d.Need, GameClock.Now, d.TopUp);
                if (spare == null) { return Appraisal.Blocked("備品拿不到"); }
            }
            if (spare.IsOwnedBy(bot)) { return ChoreBoard.Trip(bot, null, item.CurrentHull, cls); }
            return ChoreBoard.Trip(bot, spare.CurrentHull, item.CurrentHull, cls, spare.ID);
        }

        /// <summary>
        /// The grant: the bot's own spare (the old pick's), then the old Start with the lease (no errand claim). No spare it may
        /// take, or the machine taken meanwhile: no actuation (the board lets the lease go).
        /// </summary>
        private static Actuation Act(Machine machine, BoardLease lease)
        {
            var bot = lease.Bot;
            var d = machine.Due;
            double now = GameClock.Now;
            if (bot == null || !BoardOn || machine.Item.Removed || TripOf(machine) != null || !machine.Offering) { return null; }
            var spare = PickSpare(machine, bot, d.Level, d.Need, now, d.TopUp);
            if (spare == null) { return null; }
            string whose = HomeScope.PlaceOf(spare.Submarine) == machine.Place ? $"{PlaceWord(machine.Place)}的"
                : FuelDrawn(machine, spare) ? $"{PlaceWord(HomeScope.PlaceOf(spare.Submarine))}多的，轉給{PlaceWord(machine.Place)}" : $"{PlaceWord(HomeScope.PlaceOf(spare.Submarine))}的，維生借用";
            Start(machine, bot, spare, d.Critical, d.TopUp, now,
                $"{d.What} → {bot.Name} 去換上 {spare.Name}（{spare.ConditionPercentage:0}%，{whose}）｜工作板{(d.Critical ? "｜維生，優先" : d.TopUp ? $"｜離家前補滿（低於 {Leave(machine):0}%）" : "")}",
                lease);
            if (TripOf(machine) is not Job job || job.Lease != lease) { return null; }
            machine.Bound = job.Objective;
            machine.BoundBot = bot;
            d.Since = double.NaN;
            return ChoreBoard.Bound(job.Objective, (float)JobTimeout);
        }

        /// <summary>
        /// The job is still wanted: the machine is due and offered, or a grant's swap is under way, or its spent unit is
        /// still being stowed (the lease lasts until the objective is done, so the stow isn't cut off).
        /// </summary>
        private static bool Wanted(Machine machine)
        {
            if (!BoardOn || machine.Item.Removed) { return false; }
            if (machine.Offering || TripOf(machine) != null) { return true; }
            var bound = machine.Bound;
            if (bound == null) { return false; }
            var bot = machine.BoundBot;
            return !bound.Done && !bound.Abandon && bot != null && !bot.Removed && Executor.Alive(ManagerOf(bot), bound);
        }

        /// <summary>
        /// A swap's lease ended. Before the swap: the holder's fault (no show, stalled, failed, unreachable) counts as a
        /// failed swap (<see cref="Failed"/>: the machine waits longer, the spare is passed over); otherwise (an order, more
        /// urgent work, withdrawn) it is put down and offered again after the short wait. After the swap: nothing to settle.
        /// </summary>
        private static void Ended(Machine machine, BoardLease lease, LeaseEnd end, string why)
        {
            if (machine.Bound != null && machine.BoundBot == lease.Bot) { (machine.Bound, machine.BoundBot) = (null, null); }
            if (TripOf(machine) is not Job job || job.Lease != lease) { return; }
            double now = GameClock.Now;
            string words = string.IsNullOrEmpty(why) ? EndCauses.Words(lease.EndCause) : why;
            if (EndCauses.Penalised(lease.EndCause))
            {
                Failed(machine, job, $"工作板：{words}", now);
                return;
            }
            Release(machine, job, $"工作板收回：{words}");
            // Handed to somebody else: he starts at once (2.27.0).
            if (end != LeaseEnd.Relieved) { machine.CooldownUntil = now + FailCooldown; }
        }

        /// <summary>
        /// The swap is done (Follow): a lease that still carries the stow of the spent unit is shown as the ordinary chore
        /// it is now (Upkeep, the ordinary priority), not as life support.
        /// </summary>
        private static void SwappedOnBoard(Machine machine, Job job)
        {
            if (job.Lease == null || !job.Lease.Live || machine.Job == null) { return; }
            machine.Job.Offer = OfferFor(machine, false, Settings.Priority);
        }
    }
}
