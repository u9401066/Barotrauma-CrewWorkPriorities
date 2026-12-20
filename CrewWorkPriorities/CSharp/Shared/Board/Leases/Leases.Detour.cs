// 2.21.1 (Q2 lease core, review fixes 2): which leases the arrival watchdog watches, and why a holder isn't walking to its
// site for now (a detour of the work, not being stuck). Split out of Leases.Watch.cs.
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The arrival watchdog's view of a holder off the way: what it watches, and the detours that aren't being stuck.</summary>
    internal static partial class Leases
    {
        /// <summary>The detour of a shared loop at work on another target of the same kind (another patient, fire, breach).</summary>
        internal const string LoopElsewhere = "同一個迴圈在別處做";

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
        /// Why the holder isn't walking to the site for now, by its work (null: it is, or should be, and the watchdog measures):
        /// "同一個迴圈在別處做" (the lease's shared loop is current and aims at another target: another patient, another fire's
        /// room, a breach elsewhere; on the lease's own target, or one it can't tell, it is the walk there and is measured);
        /// "先拿裝備" (vanilla fetching an item or a suit inside the lease's own objective: the medicine, the welder, the
        /// suit for the way); "自己的事" (the bot's own need under way: a suit-up or its own care, current now; an errand or
        /// stowing a suit isn't one: it parks by itself once the bot is called away); "在做別的工作" (the lease's objective isn't current and vanilla has the bot on other work: outranked, not stuck).
        /// </summary>
        internal static string Detour(BoardLease lease, Character bot, AIObjectiveManager manager)
        {
            var own = lease.Objective;
            bool ownCurrent = own != null && Executor.InCurrent(bot, own);
            if (ownCurrent && SharedWork(lease))
            {
                var aim = Executor.AimOf(own);
                if (aim != null && !OnTarget(lease, aim)) { return LoopElsewhere; }
                if (aim != null && !lease.OwnAimNoted)
                {
                    lease.OwnAimNoted = true;
                    Audit.Count(Audit.Mechanism.Watchdog, "共用迴圈在本目標（照常量）");
                }
            }
            if (ownCurrent && own.GetSubObjectivesRecursive(true).Any(o => o is AIObjectiveFindDivingGear || o is AIObjectiveGetItem)) { return "先拿裝備"; }
            if (byBot.TryGetValue(bot, out var list))
            {
                foreach (var l in list)
                {
                    if (l == lease || !l.Live || l.State == LeaseState.Parked || l.Kind is not (WorkKind.SuitUp or WorkKind.SeekCare or WorkKind.SelfCare)) { continue; }
                    if (l.Objective == null || Executor.InCurrent(bot, l.Objective)) { return "自己的事"; }
                }
            }
            var current = manager?.CurrentObjective;
            if (own != null && !ownCurrent && current != null && current is not AIObjectiveIdle && !Roster.IdleLike(current)) { return "在做別的工作"; }
            return null;
        }

        /// <summary>
        /// The loop's aim is this lease's own target: its patient (Treat), the lease's room (a fire), its item or a breach or
        /// device in its room (a duty). Anything else it can't place counts as its own (measured).
        /// </summary>
        private static bool OnTarget(BoardLease lease, Entity aim)
        {
            int site = lease.Offer.SiteHull, target = lease.Key.Target;
            return aim switch
            {
                Character patient => patient.ID == target,
                Hull room => room.ID == site || room.ID == target,
                Gap gap => gap.linkedTo.Any(e => e != null && (e.ID == site || e.ID == target)),
                Item item => item.ID == target || (item.CurrentHull != null && (item.CurrentHull.ID == site || item.CurrentHull.ID == target)),
                _ => true,
            };
        }

        /// <summary>
        /// Dev harness only (cwp_devtest's invasive board smoke; 2.22.9 review removal-9: the probe's request lives in Board/,
        /// so no owner outside the board requests a lease, R23): a temporary Errand lease pinned to <paramref name="bot"/>
        /// whose presence test throws, so a sweep must park it and count one strike instead of crashing.
        /// </summary>
        internal static AdmitVerdict FaultingProbe(Character bot, out BoardLease lease, out string why)
        {
            var offer = new WorkOffer(new WorkKey(WorkKind.Errand, bot.ID, 9901), "測試：會出錯的租約", "DevTest", 10f, cls: WorkClass.Upkeep, pinnedTo: bot.ID);
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, float.NaN, null, FreeFlags.None, FreeClaims.None);
            return Request(bot, offer, need, "測試", null, () => throw new System.InvalidOperationException("測試用的出錯"), out lease, out why);
        }
    }
}
