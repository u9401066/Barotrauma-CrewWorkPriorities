using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The empties on the crew roster (2.21.0, phase 3): the free test of a trip asks <see cref="Roster.Free(Character, in FreeNeed, string, bool)"/>
    /// with 2.20.7's own verdict (which decides while the board isn't active, so cwp_board off is 2.20.7; a tethered reactor
    /// warden is refused a trip into the station), and with &lt;Board claims&gt; on every trip is a pinned Errand lease (source
    /// 27): its presence is the trip's objective, and a lease that expires because the bot stopped doing it ends the trip at
    /// once instead of after its 240 s timeout.
    /// </summary>
    internal static partial class Empties
    {
        /// <summary>The Errand lease's source id (WorkKey.Sub) for the empties' trips.</summary>
        private const int ErrandSource = 27;
        /// <summary>The 2.20 claims the empties' free test has always respected.</summary>
        private const FreeClaims ErrandClaims = FreeClaims.Trip | FreeClaims.Gunner | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer;

        /// <summary>
        /// The bot may take an empties trip now (see <see cref="PickBot"/>); <paramref name="item"/>: it can carry that too;
        /// <paramref name="far"/>: the trip goes into our station (far work, refused by a tether).
        /// </summary>
        private static bool Free(Character c, Item item, bool far = false)
        {
            if (c == null || c.Removed || c.IsDead || !c.IsBot) { return false; }
            // The site's own conditions, kept whatever decides: at home, a human AI with a free hand, no trip of ours, no gear order.
            if (c.CurrentHull == null || !HomeScope.IsAtHome(c)) { return false; }
            if (c.AIController is not HumanAIController ai || c.Inventory is not CharacterInventory inv || c.LockHands || !WorldState.HasHands(c, both: false)) { return false; }
            if (trips.ContainsKey(c)) { return false; }
            var manager = ai.ObjectiveManager;
            if (DivingGear.OrderKeepsGear(manager)) { return false; }
            // 2.20.7's free test: managed, available, no order, no other managed trip, none of its claims, nothing above the empties.
            var current = manager.CurrentObjective;
            bool legacy = Config.IsManagedBot(c) && WorldState.IsAvailable(c) && !Escort.HasActiveOrders(manager) && Managed.Active(manager, out _) == null &&
                !Gunnery.IsGunner(c) && !FireFighting.IsAssigned(c) && !BuddyAid.IsHelping(c) && !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c) &&
                (current == null || current is AIObjectiveIdle || current.Priority < Settings.Priority);
            var need = FreeNeed.Legacy(Settings.Priority, ErrandClaims, FreeFlags.Aboard | FreeFlags.MainSub | (far ? FreeFlags.Far : FreeFlags.None), item?.CurrentHull);
            if (!Roster.Free(c, need, "Empties.Free", legacy)) { return false; }
            if (item == null || item.GetRootInventoryOwner() == c) { return true; }
            return inv.IsAnySlotAvailable(item) || c.HeldItems.All(h => h == null || (h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h)));
        }

        /// <summary>
        /// The routine's look into a bot's pockets (Empties.Survey): a managed bot at home, asked through the roster with 2.20.7's
        /// own test (no order check: what a bot carries is listed whatever it does; its trip asks <see cref="Free"/> later).
        /// </summary>
        private static bool PocketsListed(Character c)
        {
            if (c.Removed || c.Inventory is not CharacterInventory) { return false; }
            bool legacy = !c.IsDead && c.IsBot && Config.IsManagedBot(c) && HomeScope.IsAtHome(c);
            return Roster.Free(c, FreeNeed.Legacy(float.NaN, FreeClaims.None, FreeFlags.Aboard | FreeFlags.AllowOrdered), "Empties.Survey", legacy) && HomeScope.IsAtHome(c);
        }

        /// <summary>
        /// With &lt;Board claims&gt; on (WorkBoard.IsOn(Errand)): the trip becomes a pinned Errand lease on its bot (key
        /// errand:item/27), present while its objective runs; when the lease ends for the bot not doing it (expired, unfit) the
        /// trip is taken off at the next settle. Inside WorkBoard.Guard: a failure costs only the log line.
        /// </summary>
        private static void RegisterErrand(Trip trip)
        {
            if (!WorkBoard.IsOn(WorkKind.Errand)) { return; }
            WorkBoard.Guard(WorkKind.Errand, () =>
            {
                var station = HomeScope.Station;
                bool far = station != null && (trip.Item.Submarine == station || trip.Target?.Submarine == station);
                var site = trip.Target?.CurrentHull ?? trip.Item.CurrentHull;
                var offer = new WorkOffer(new WorkKey(WorkKind.Errand, trip.Item.ID, ErrandSource), $"空罐回收：{trip.What}", "空罐回收",
                    LeaseRules.ClassValue(WorkClass.Upkeep), siteHull: site?.ID ?? 0, cls: WorkClass.Upkeep, needs: far ? WorkNeeds.Far : WorkNeeds.None);
                var need = FreeNeed.Legacy(Settings.Priority, ErrandClaims, FreeFlags.Aboard | FreeFlags.MainSub | (far ? FreeFlags.Far : FreeFlags.None), site);
                var objective = trip.Objective;
                var manager = trip.Manager;
                Leases.Request(trip.Bot, offer, need, $"空罐回收：{trip.What}", objective,
                    () => manager.Objectives.Contains(objective) && !objective.IsCompleted && !objective.Abandon,
                    out trip.Lease, out _,
                    ended: (lease, end, why) =>
                    {
                        if (trip.Lease != lease) { return; }
                        trip.Lease = null;
                        if (end == LeaseEnd.Expired || end == LeaseEnd.Unfit) { trip.LeaseOver = string.IsNullOrEmpty(why) ? end.ToString() : why; }
                    });
            }, null);
        }

        /// <summary>
        /// The trip is settled: its Errand lease (if any) is released as done, also when the board was switched off or to
        /// shadow during the trip (Guard then runs only the legacy action, which releases it quietly: a lease granted earlier
        /// never outlives its trip).
        /// </summary>
        private static void ReleaseErrand(Trip trip)
        {
            var lease = trip.Lease;
            if (lease == null) { return; }
            trip.Lease = null;
            WorkBoard.Guard(WorkKind.Errand, () => Leases.Release(lease, LeaseEnd.Done, "空罐回收結束"), () =>
            {
                try { Leases.Release(lease, LeaseEnd.Done, "空罐回收結束"); }
                catch (System.Exception e) { ModLog.Error("Empties.ReleaseErrand", e); }
            });
        }
    }
}
