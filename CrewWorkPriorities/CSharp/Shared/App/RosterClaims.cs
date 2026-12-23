// target: CrewWorkPriorities/CSharp/Shared/App/RosterClaims.cs
// contract 2.21.0 (base commit; real: these are today's predicates). Owner after fan-out: WP3 roster.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the roster (Board layer) needs to know from the features about a bot: player orders, fitness, reflexes and the
    /// 2.20 claims, connected here once (App knows the features; the board doesn't). Each claim is the predicate its owner
    /// already has; as a kind moves onto the board its lease says the same and the claim can be dropped from here.
    /// </summary>
    internal static class RosterClaims
    {
        /// <summary>Connects the roster's delegates (from Wiring).</summary>
        public static void Connect()
        {
            // 2.22.6.1 H7 review (<IncidentFixes ownsortie>): the holder of a live Boarding/Extract lease is "ordered" only by a
            // player's own order, not by the cover sortie its own grant started (Escort.SendGuard's Auto escort, which
            // HasActiveOrders counts). Everywhere the roster asks: its row stays assignable (the clearing keeps its bid on its
            // own key), Roster.WhyNot's order check and the bots' machine (BotStates.Blocks) let it bid. A bot sent out by
            // anything else, or whose lease has ended, still counts as ordered. Off: 2.22.6's HasActiveOrders for everyone.
            Roster.Ordered = m => Fixes.OwnSortie.On && Leases.HoldsOwnSortie(m?.character) ? Escort.HasPlayerOrders(m) : Escort.HasActiveOrders(m);
            // 2.22.6.1 H7 (<IncidentFixes ownsortie>): a Boarding/Extract lease is parked only for a player's own order.
            Roster.PlayerOrdered = Escort.HasPlayerOrders;
            Roster.Unfit = c => Casualty.IsWounded(c) || Triage.OffDuty(c);
            Roster.LightDuty = Casualty.OnLightDuty;
            // The suit run when it is urgent (its own room about to crush it: SuitRun.Urgent, priority 96) is a reflex too.
            Roster.InReflex = c => FireSafety.Escaping(c) || Meltdown.Evacuating(c) || SelfRescue.IsBreaching(c) || SuitRun.Urgent(c);
            Roster.Claimed = Claimed;
            Roster.KeptAtPost = Gunnery.KeptAtPost; // 2.25.2: a gunner under fire stays at the gun
            // 2.22.1: docked at home, vanilla's cleanup spinning on refused items is idle too (HomeLoop.IdleLike).
            // 2.25.0 (W3): idle on purpose, and why a home job costs a bot infinity (for the idle count's reasons).
            IdleWatch.OnPurpose = RestsOnPurpose;
            WorkBoard.CostWhy = HomeJobs.WhyNoCost;
            Roster.IdleLike = o => o is AIObjectiveIdle || o is AIObjectiveStandBy || HomeLoop.IdleLike(o);
            // 2.21.0: the reactor warden says why it doesn't take far work (rate-limited inside).
            Roster.TetherRefused = ReactorFuel.SayFar;
        }

        /// <summary>
        /// Why an idle bot stands there on purpose (null: it doesn't): a player's order, standing by (told to, or kept back by the
        /// board as a reserve for repairs or patients, 2.26.0), a post it is tethered to, the sub watch, wounds; docked with the
        /// home's work done, the rest.
        /// </summary>
        private static string RestsOnPurpose(Character c)
        {
            var manager = (c.AIController as HumanAIController)?.ObjectiveManager;
            if (manager?.CurrentObjective is AIObjectiveStandBy) { return "待命"; }
            if (Roster.Ordered(manager)) { return "照玩家命令"; }
            if (SubWatch.IsWatch(c)) { return "留船值班"; }
            if (Leases.TetherOf(c) != null) { return "守著崗位"; }
            if (Leases.CurrentOf(c) is BoardLease { Hold: LeaseHold.Reserve }) { return "待命"; }
            if (Roster.Unfit(c)) { return "受傷或輪休"; }
            return HomeLoop.Resting ? "家裡的事做完了，休息" : null;
        }

        /// <summary>The first of the named claims the bot has, in words (null: none).</summary>
        public static string Claimed(Character c, FreeClaims f)
        {
            if (c == null) { return null; }
            if ((f & FreeClaims.Post) != 0 && Gunnery.HoldsPost(c)) { return "在砲位"; }
            if ((f & FreeClaims.Gunner) != 0 && Gunnery.IsGunner(c)) { return "在砲塔"; }
            if ((f & FreeClaims.FireTeam) != 0 && FireFighting.IsAssigned(c)) { return "在滅火隊"; }
            if ((f & FreeClaims.Duty) != 0 && Dispatch.HasDuty(c)) { return "有損管任務"; }
            if ((f & FreeClaims.Buddy) != 0 && BuddyAid.IsHelping(c)) { return "在幫隊友"; }
            if ((f & FreeClaims.Rescuer) != 0 && OutsideRescue.IsRescuer(c)) { return "在艙外救人"; }
            if ((f & FreeClaims.Breach) != 0 && SelfRescue.IsBreaching(c)) { return "在破牆脫困"; }
            if ((f & FreeClaims.Helper) != 0 && Teamwork.IsHelper(c)) { return "在幫忙"; }
            if ((f & FreeClaims.Refueling) != 0 && ReactorFuel.IsRefueling(c)) { return "在換燃料棒"; }
            if ((f & FreeClaims.Trip) != 0 && (c.AIController as HumanAIController)?.ObjectiveManager is AIObjectiveManager m && Executor.Trips.Active(m, out _) != null) { return "在跑腿"; }
            if ((f & FreeClaims.Caregiver) != 0 && WorldState.IsCaregiver(c)) { return "要留給病人"; }
            return null;
        }
    }
}
