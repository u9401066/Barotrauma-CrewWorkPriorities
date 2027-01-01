using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The Help kind's callbacks (2.21.0 g2 on the work board): who may run (anyone fit, at home and not busy but the rescuer and the
    /// patient), what a runner costs (its walk to the life-saver and on to the rescuer, or straight to the rescuer with one
    /// in its pocket), and what a grant does (Teamwork.RequestLifeSaver for that runner, bound to the lease); a lease that
    /// ends before the delivery stops the run. Patients.HelpSpec hands them to the executor.
    /// </summary>
    internal static partial class Resuscitation
    {
        /// <summary>The runner's free test: at home, fit (Life class: the roster's unfit claim is asked too), not escaping.</summary>
        internal static FreeNeed HelpNeed(WorkOffer offer)
        {
            var site = offer.SiteHull > 0 ? Entity.FindEntityByID((ushort)offer.SiteHull) as Hull : null;
            return new FreeNeed(WorkKind.Help, WorkClass.Life, float.NaN, site, FreeFlags.Aboard, FreeClaims.Escape | FreeClaims.Unfit);
        }

        /// <summary>
        /// A runner's seconds to bring the life-saver, plus what its run costs the patients waiting for it (2.22.10.2 K3:
        /// <see cref="Teamwork.MayRun"/>'s wait, so a medic at work or the surgeon an operation waits for is sent only when
        /// nobody else gets there sooner). +infinity: the rescuer, the patient, not fit to run (MayRun), busy, or no way to it.
        /// </summary>
        internal static float HelpCost(Character bot, WorkOffer offer)
        {
            var f = FetchOf(offer.Key.Target);
            if (f?.Change != null)
            {
                return f.Runner == bot && f.Change.Current(f, GameClock.Now)
                    ? Teamwork.RunSeconds(bot, f.Item, f.Change.Next) : float.PositiveInfinity;
            }
            if (f == null || bot == null || bot == f.Rescuer || f.Delivery?.HandedOver == true ||
                !HelpRecipient(f.Patient, f.Rescuer) || !Teamwork.MayRun(bot, f.Patient, out float wait)) { return float.PositiveInfinity; }
            bool carrying = bot.Inventory?.FindItem(DeliveryMatch(f.Ids), recursive: true) != null;
            if (Busy(bot, offer.Key, carrying)) { return float.PositiveInfinity; }
            // Do not transfer an active delivery just because a different bot is closer to the now empty locker.
            if (f.Runner != bot && ActiveDelivery(f, f.Rescuer, GameClock.Now, out _)) { return float.PositiveInfinity; }
            if (carrying) { return HullChart.Seconds(bot, f.Rescuer.CurrentHull) + 2f + wait; }
            return Teamwork.RunSeconds(bot, f.Item, f.Rescuer) + wait;
        }

        /// <summary>
        /// Busy for a run, as the direct path's Teamwork.PickHelper saw it: dragging someone (a Carry lease), giving vanilla
        /// first aid without being a medic or holding a Treat lease, or doing something it ranks at the hand-over's priority or
        /// above (a fight, an escape, another rescue). Its own run doesn't count. 2.22.10.2 K3: a caregiver at a patient and a
        /// Treat holder are no longer barred here; their patient's wait is in the cost (<see cref="Teamwork.RunWait"/>).
        /// </summary>
        private static bool Busy(Character bot, WorkKey key, bool carrying)
        {
            if (bot.AIController is not HumanAIController ai) { return true; }
            if (Leases.Holder(key)?.Bot == bot) { return false; }
            if (Leases.Holds(bot, WorkKind.Carry)) { return true; }
            // A helper going to this patient can bring the bag it already has. Never divert hands on a patient.
            if (MedicDuty.RescueTarget(ai) is Character target && !WorldState.IsCaregiver(bot) && !Leases.Holds(bot, WorkKind.Treat) &&
                (!carrying || target.ID != key.Target || bot.SelectedCharacter != null || bot.CanInteractWith(target))) { return true; }
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && current is not AIObjectiveIdle && !Roster.IdleLike(current) && current.Priority >= Teamwork.LifeSaverPriority;
        }

        /// <summary>Granted: the run starts for the lease's bot and is bound to the lease; it couldn't: the lease goes and the runner is asked for directly.</summary>
        internal static void HelpGranted(BoardLease lease)
        {
            var f = FetchOf(lease.Key.Target);
            if (f == null)
            {
                Leases.Release(lease, LeaseEnd.Released, "不用了");
                return;
            }
            if (f.Change != null && f.Change.Help == lease && f.Change.Current(f, GameClock.Now)) { return; }
            if (f.Delivery?.HandedOver == true || f.Change != null || !HelpRecipient(f.Patient, f.Rescuer))
            {
                EndFetch(f, "救護人員換手");
                return;
            }
            if (RunnerOf(f.Patient) is Character other && other != lease.Bot)
            {
                // A run asked for directly meanwhile serves: the lease isn't needed.
                if (f.Direct)
                {
                    Leases.Release(lease, LeaseEnd.Released, $"{other.Name} 已經在送");
                    return;
                }
                // A board run whose lease was handed to this bot (the old runner was relieved): it stops, this one runs.
                Teamwork.CancelLifeSaver(f.Patient, $"交給 {lease.Bot?.Name}", other);
            }
            // 2.22.10.1 review (correct-r1-3): the item the rescuer's decision chose (over the dock: the only one that gets there).
            // Round 2 (correct-r2-1, D1): only with <CareFixes bringacross> on; off, the run picks as 2.22.10 did (NearestSpare).
            var run = Teamwork.RequestLifeSaver(lease.Bot, f.Rescuer, f.Patient, f.Ids, Fixes.CareBringAcross.On ? f.Item : null, f.Across, f.Airway);
            if (run == null)
            {
                // 2.22.9 review (spec-14): no direct pick after a failed grant; the rescuer calls. 2.22.9 recheck 2 (r2a-5): the
                // task stays up (not Direct, not resolved): this bot is kept off it for a while (failure memory) and the lease
                // goes, so the next solve may grant another runner (RunnerTick's "the board keeps looking").
                FailMemory.Note(lease.Bot, lease.Key, EndCause.Failed, GameClock.Now, "拿不到救命品");
                Leases.Release(lease, LeaseEnd.Released, $"{lease.Bot?.Name} 拿不到");
                f.Plan = CprFetch.Runner;
                Call(f);
                return;
            }
            // A lender or the runner's own pocket can win over the proposed locker copy.
            if (run.Item != null) { f.Item = run.Item; }
            f.Delivery = run;
            run.RecipientLost = () => f.Delivery == run && PassingToPrimary(f, GameClock.Now);
            Executor.Bind(lease, run);
            // 2.22.10.2 K3: a medic at work went because nobody else got there sooner: said once per patient.
            Teamwork.NoteBusyRunner(lease.Bot, f.Patient, run.Item);
            // An earlier holder's end may have set the plan to calling meanwhile: a runner is on its way again.
            f.Plan = CprFetch.Runner;
            SentRunner(f, lease.Bot);
        }

        /// <summary>
        /// Ended before the delivery (not resolved by the rescuer): the run stops, the rescuer's next decision plans again.
        /// A reset (the board or Help switched off, three strikes, the task gone) stops nothing: with Help off a run already
        /// carrying the life-saver is left to finish (never dropped halfway), and no new runner is picked; with the board still
        /// on, RunnerTick's "lease gone" rule decides.
        /// </summary>
        internal static void HelpEnded(BoardLease lease, LeaseEnd end, string why)
        {
            if (end == LeaseEnd.Done || lease?.Key.Target is not int id || Entity.FindEntityByID((ushort)id) is not Character patient) { return; }
            if (end == LeaseEnd.Reset || !WorkBoard.IsOn(WorkKind.Help))
            {
                if (!WorkBoard.IsOn(WorkKind.Help) && FetchOf(id) is Fetch handed && !handed.Direct)
                {
                    handed.Direct = true;
                    ResolveHelp(handed, why);
                }
                return;
            }
            // An old callback can arrive after this same runner has already accepted a replacement run.
            var f = FetchOf(id);
            if (f?.Delivery != null && f.Delivery != lease.Objective) { return; }
            // The lease still names the run it was bound to (Leases.End detaches it without forgetting it): only that run stops.
            if (lease.Objective is AIObjective run && run.character == lease.Bot && !run.IsCompleted && !run.Abandon) { Teamwork.CancelLifeSaver(patient, why, lease.Bot); }
            if (f != null && f.Runner == lease.Bot) { f.Runner = null; f.Plan = CprFetch.CallAndCpr; }
        }

        /// <summary>The runner's hand-over stays at least at the downed's priority (unless the runner is badly hurt itself).</summary>
        internal static float HelpBand(BoardLease lease, AIObjective objective, float ruled) =>
            Casualty.IsWounded(lease.Bot) ? ruled : Math.Max(ruled, Teamwork.LifeSaverPriority);

        /// <summary>
        /// Present: its hand-over is what the runner does now (the first seconds after the grant count too: the Apply that
        /// starts it, the sort that puts it first). One that sits in the list behind other work isn't a run: the lease parks
        /// and expires, the run stops and the rescuer plans again.
        /// </summary>
        internal static bool HelpPresent(BoardLease lease)
        {
            if (lease?.Bot?.AIController is not HumanAIController ai) { return false; }
            bool starting = GameClock.Now - lease.GrantedAt < BoardGrace;
            if (lease.Objective == null) { return starting; }
            if (!Executor.Alive(ai.ObjectiveManager, lease.Objective)) { return false; }
            return starting || RosterSweep.Doing(lease.Bot, lease.Objective);
        }

        /// <summary>The record of the patient with this entity id (null: none).</summary>
        private static Fetch FetchOf(int patientId)
        {
            foreach (var f in fetches.Values)
            {
                if (f.Patient.ID == patientId) { return f; }
            }
            return null;
        }
    }
}
