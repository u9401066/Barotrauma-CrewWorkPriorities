using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The 1 Hz sweep: presence (park, expire), the holder's avail (ordered, reflex, unfit, gone) and resuming.</summary>
    internal static partial class Leases
    {
        /// <summary>A reflex parks a lease at most this long before it expires (Life: <see cref="ReflexLifeHold"/>).</summary>
        public const float ReflexHold = 15f;
        /// <summary>A reflex parks a Life lease at most this long.</summary>
        public const float ReflexLifeHold = 3f;
        /// <summary>No lease stays parked longer than this, whatever the cause.</summary>
        public const float LongestPark = 600f;

        /// <summary>The 1 Hz sweep: presence (park, expire), the holder's avail (ordered, reflex, unfit, gone).</summary>
        public static void Sweep(double now)
        {
            scratch.Clear();
            scratch.AddRange(all);
            travelling = 0;
            foreach (var lease in scratch)
            {
                if (!lease.Live) { continue; }
                try { SweepOne(lease, now); }
                catch (Exception e) { WorkBoard.Strike(lease.Kind, e); }
            }
            scratch.Clear();
            // The watchdog's "看了幾件": a count that stays 0 all round means it reads the wrong leases.
            if (travelling > 0) { Audit.Watched(Audit.Mechanism.Watchdog, "前往中的租約", travelling); }
        }

        /// <summary>One lease's second: gone, unfit, parked (its cause's way back or expiry), ordered, reflex, presence.</summary>
        private static void SweepOne(BoardLease lease, double now)
        {
            var bot = lease.Bot;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (bot == null || bot.Removed || bot.IsDead || !Config.IsManagedBot(bot) || manager == null)
            {
                End(lease, LeaseEnd.Reset, "持有者不在了", silent: true, EndCause.Unfit, Audit.Mechanism.Sweep);
                return;
            }
            if (Facts.Reserved(bot))
            {
                End(lease, LeaseEnd.Released, "其他模組已保留船員", silent: false, EndCause.Handed, Audit.Mechanism.Sweep);
                return;
            }
            // 2.22.10 audit (departure-1): a job granted on its own free test without the Unfit claim (the departure recall's
            // walk aboard) keeps a wounded holder; being downed still ends it below. Audit 2 (a2a-1): the job is found by its
            // lease or key, not by Plan (the clearing's Grant sets Plan to the boxed Appraisal for a board-solved Job).
            var job = lease.Kind == WorkKind.Job ? BoardJobs.OfLease(lease) ?? BoardJobs.Of(lease.Key) : null;
            bool fitAsked = !(job?.Need != null && (lease.Need.Claims & FreeClaims.Unfit) == 0);
            bool unfit = fitAsked && lease.Hold != LeaseHold.Pinned && lease.Class != WorkClass.Life && Roster.Unfit(bot);
            if (unfit)
            {
                End(lease, LeaseEnd.Unfit, "受傷或不適合值勤", silent: false, EndCause.Unfit, Audit.Mechanism.Sweep);
                return;
            }
            // Out cold, paralysed or without hands: no work at all, of any class (Casualty drops the wounded state once a bot
            // is down, so Unfit alone would let a downed bot hold on to his work). Its own needs stay.
            if (lease.Hold != LeaseHold.Pinned && !WorldState.IsAble(bot))
            {
                End(lease, LeaseEnd.Unfit, "倒下了", silent: false, EndCause.Unfit, Audit.Mechanism.Sweep);
                return;
            }
            // 2.22.6.1 H7 (<IncidentFixes ownsortie>): the board's own cover sortie is not a player's order. A Boarding or
            // Extract grant starts the bot's sortie (Escort.SendGuard: an Auto escort, which Escort.HasActiveOrders counts), so on
            // 12-18 such a lease was parked 「玩家命令」 a second after its grant and the board drew the next bot (7 in 3 s).
            bool ordered = Fixes.OwnSortie.On && OwnSortie(lease) ? Roster.PlayerOrdered(manager) : Roster.Ordered(manager);
            bool reflex = Roster.InReflex(bot);
            var spec = Executor.Spec(lease.Kind);
            // 2.21.1 (WP9): vanilla's events on the objective (armed again), whether it is selected now, and what ended it by itself.
            Executor.Rearm(lease);
            if (lease.Objective != null && Executor.InCurrent(bot, lease.Objective)) { lease.SelectedAt = now; }
            if (ObjectiveEnded(lease, spec, manager, now) || Overdrawn(lease, manager, ordered, reflex, now)) { return; }
            if (lease.State == LeaseState.Parked)
            {
                SweepParked(lease, spec, manager, ordered, reflex, now);
                return;
            }
            if (ordered)
            {
                ParkNow(lease, ParkCause.Ordered, "玩家命令", null, now);
                return;
            }
            if (reflex)
            {
                ParkNow(lease, ParkCause.Reflex, "反射動作（逃生）", null, now);
                return;
            }
            if (Present(lease, spec, manager, parked: false))
            {
                lease.LastBeat = now;
                // A lease without an objective is "selected" while its owner's presence test passes.
                if (lease.Objective == null) { lease.SelectedAt = now; }
                if (lease.State == LeaseState.Travelling && lease.Offer.SiteHull > 0 && bot.CurrentHull?.ID == lease.Offer.SiteHull)
                {
                    SetState(lease, LeaseState.Working, "到了");
                    Arrival(lease, now);
                }
            }
            else if (LeaseRules.ShouldPark(lease.ToRow(), now, spec.ParkAfter))
            {
                ParkNow(lease, ParkCause.Absent, $"沒在做（在做 {Doing(manager)}）", null, now);
            }
            if (lease.Live && lease.State == LeaseState.Travelling) { Watchdog(lease, bot, manager, now); }
        }

        /// <summary>Also recognise the pinned continuation after a boarding guard changes to a regular escort.</summary>
        internal static bool OwnSortie(BoardLease lease) =>
            lease.Kind == WorkKind.Boarding || lease.Kind == WorkKind.Extract ||
            (lease.Kind == WorkKind.Job && (BoardJobs.OfLease(lease) ?? BoardJobs.Of(lease.Key))?.OwnSortie == true);

        /// <summary>
        /// 2.22.6.1 H7 review: the bot holds a live Boarding or Extract lease (any state), so the escort sortie it runs is the
        /// board's own (RosterClaims wires Roster.Ordered to count only a player's order for such a holder).
        /// </summary>
        internal static bool HoldsOwnSortie(Character bot)
        {
            if (bot == null || !byBot.TryGetValue(bot, out var list)) { return false; }
            foreach (var l in list)
            {
                if (l.Live && OwnSortie(l)) { return true; }
            }
            return false;
        }

        /// <summary>A parked lease's second: its cause's way back (and the holder still free for it), or its expiry.</summary>
        private static void SweepParked(BoardLease lease, KindSpec spec, AIObjectiveManager manager, bool ordered, bool reflex, double now)
        {
            float expireAfter = float.IsNaN(spec.ExpireAfter) ? LeaseRules.ExpireAfter(lease.Class) : spec.ExpireAfter;
            double parkedFor = now - lease.ParkedAt;
            if (double.IsNaN(parkedFor)) { parkedFor = 0; }
            switch (lease.Cause)
            {
                case ParkCause.Absent:
                    // The bot did something else of its own: back when the lease's objective is ahead again, else gone after ExpireAfter.
                    if (!ordered && !reflex && AheadAgain(lease, spec, manager) && Free(lease)) { ResumeNow(lease, now); }
                    else if (parkedFor > expireAfter) { Expire(lease, manager, AbsentCause(lease, manager)); }
                    return;
                case ParkCause.Reflex:
                    if (parkedFor > (lease.Class == WorkClass.Life ? ReflexLifeHold : ReflexHold)) { Expire(lease, manager, EndCause.Reflex); return; }
                    if (!reflex && !ordered && Free(lease)) { ResumeNow(lease, now); return; }
                    break;
                case ParkCause.Ordered:
                    if (!ordered && !reflex && Free(lease)) { ResumeNow(lease, now); return; }
                    break;
                case ParkCause.Preempted:
                    if ((lease.ParkedBy == null || !lease.ParkedBy.Live) && !ordered && !reflex && Free(lease)) { ResumeNow(lease, now); return; }
                    break;
            }
            // Parked for a cause outside the work: present while its objective is alive (a parked objective can't be current).
            if (Present(lease, spec, manager, parked: true)) { lease.LastBeat = now; }
            if (LeaseRules.ShouldExpire(lease.ToRow(), now, spec.ParkAfter, spec.ExpireAfter) || parkedFor > LongestPark) { Expire(lease, manager, ParkedCause(lease.Cause)); }
        }

        /// <summary>The lease expires with its cause (4c): its slot reopens now, the journal names what the holder is doing instead.</summary>
        private static void Expire(BoardLease lease, AIObjectiveManager manager, EndCause cause) =>
            End(lease, LeaseEnd.Expired, Doing(manager), silent: false, cause, Audit.Mechanism.Sweep);

        /// <summary>
        /// A presence-parked lease's objective would win again: the holder is idle, at the lease's objective, or busy with
        /// something below what the 2.20.7 rules gave the lease's objective before it parked. A lease without an objective,
        /// or whose objective also does other work (<see cref="KindSpec.SharedObjective"/>: Treat's RescueAll is current
        /// while the bot treats anyone), asks its presence test.
        /// </summary>
        private static bool AheadAgain(BoardLease lease, KindSpec spec, AIObjectiveManager manager)
        {
            if (lease.Objective == null) { return Present(lease, spec, manager, parked: false); }
            if (!Executor.Alive(manager, lease.Objective)) { return false; }
            if (spec.SharedObjective) { return Present(lease, spec, manager, parked: false); }
            var current = manager.CurrentObjective;
            if (current == lease.Objective) { return true; }
            // The 2.20.7 rules gave it 0 or less (an unusable turret, a medic kept from the guns): it can't win even against
            // idling, so resuming would only park it again a few seconds later, forever; it expires instead.
            if (!float.IsNaN(lease.LastRuled) && lease.LastRuled <= 0f) { return false; }
            if (current == null || current is AIObjectiveIdle || Roster.IdleLike(current)) { return true; }
            return !float.IsNaN(lease.LastRuled) && current.Priority < lease.LastRuled;
        }

        /// <summary>The holder is still free for the lease's need and holds no other unparked exclusive lease.</summary>
        private static bool Free(BoardLease lease)
        {
            if ((lease.Hold == LeaseHold.Exclusive || lease.Hold == LeaseHold.Reserve) && CurrentOf(lease.Bot, lease) != null) { return false; }
            if (lease.Hold == LeaseHold.Tether && TetherOf(lease.Bot) != null) { return false; }
            var need = lease.Need;
            // 2.22.6.1 H7 (ownsortie): the sortie the lease's own grant started is no order: only a player's own order keeps it
            // parked (the free test's order check counts every escort sortie, Escort.HasActiveOrders).
            if (Fixes.OwnSortie.On && OwnSortie(lease))
            {
                if ((lease.Bot?.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager manager && Roster.PlayerOrdered(manager)) { return false; }
                need = new FreeNeed(need.Kind, need.Class, need.BusyAbove, need.Site, need.Flags | FreeFlags.AllowOrdered, need.Claims);
            }
            try { return Roster.WhyNot(lease.Bot, need) == null; }
            catch (Exception e) { WorkBoard.Strike(lease.Kind, e); return false; }
        }

        /// <summary>
        /// Presence: the kind's test, else the owner's, else the objective alive; a reserve without an objective is present
        /// while its holder is aboard and not at a turret. While parked only "the objective is alive". An exception counts
        /// as absent and as a strike for the kind.
        /// </summary>
        private static bool Present(BoardLease lease, KindSpec spec, AIObjectiveManager manager, bool parked)
        {
            try
            {
                if (parked && lease.Objective != null) { return Executor.Alive(manager, lease.Objective); }
                if (spec.Present != null) { return spec.Present(lease); }
                if (lease.Presence != null) { return lease.Presence(); }
                if (lease.Objective != null) { return Executor.Alive(manager, lease.Objective); }
                if (lease.Hold == LeaseHold.Reserve) { return WorldState.IsAboard(lease.Bot, Submarine.MainSub) && !AtTurret(lease.Bot); }
                return false;
            }
            catch (Exception e)
            {
                WorkBoard.Strike(lease.Kind, e);
                return false;
            }
        }

        /// <summary>The bot is at a turret's controls (the turret itself or a controller linked to one).</summary>
        internal static bool AtTurret(Character bot)
        {
            var item = bot.SelectedItem ?? bot.SelectedSecondaryItem;
            if (item == null) { return false; }
            if (item.GetComponent<Turret>() != null) { return true; }
            if (item.GetComponent<Controller>() == null) { return false; }
            foreach (var linked in item.linkedTo)
            {
                if (linked is Item other && other.GetComponent<Turret>() != null) { return true; }
            }
            return false;
        }

        /// <summary>What the holder is doing now, for the journal ("修理配電箱", "閒著").</summary>
        internal static string Doing(AIObjectiveManager manager)
        {
            var current = manager?.CurrentObjective;
            if (current == null || current is AIObjectiveIdle) { return "閒著"; }
            return Journal.Describe(current);
        }
    }
}
