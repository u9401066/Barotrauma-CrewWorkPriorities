using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The empties on the crew roster (2.21.0, phase 3): the free test of a trip asks <see cref="Roster.Free(Character, in FreeNeed, string)"/>
    /// (a tethered reactor warden is refused a trip into the station; 2.22.9, D1: the roster's verdict alone, 2.20.7's old
    /// expression is gone). 2.22.7: every trip is a board job's run (ErrandSource.EmptiesTrip 27, Empties.Board.cs); the 2.21
    /// Errand lease is gone.
    /// </summary>
    internal static partial class Empties
    {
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
            if (TripOf(c) != null) { return false; }
            var manager = ai.ObjectiveManager;
            if (DivingGear.OrderKeepsGear(manager)) { return false; }
            // 2.22.9 (D1): the roster's free test alone (2.20.7's old expression is gone).
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Settings.Priority, item?.CurrentHull, FreeFlags.Aboard | FreeFlags.MainSub | (far ? FreeFlags.Far : FreeFlags.None), ErrandClaims);
            if (!Roster.Free(c, need, "Empties.Free")) { return false; }
            if (item == null || item.GetRootInventoryOwner() == c) { return true; }
            return inv.IsAnySlotAvailable(item) || c.HeldItems.All(h => h == null || (h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h)));
        }

        /// <summary>
        /// The routine's look into a bot's pockets (Empties.Survey): a managed bot at home, asked through the roster (no order
        /// check: what a bot carries is listed whatever it does; its trip asks <see cref="Free"/> later).
        /// </summary>
        private static bool PocketsListed(Character c)
        {
            if (c.Removed || c.Inventory is not CharacterInventory) { return false; }
            return Roster.Free(c, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, float.NaN, null, FreeFlags.Aboard | FreeFlags.AllowOrdered, FreeClaims.None), "Empties.Survey") && HomeScope.IsAtHome(c);
        }

        /// <summary>
        /// 2.22.7 (&lt;BoardFixes jobswave2&gt;): the board's variant of <see cref="Free"/>: only the site's own conditions (at
        /// home, a human AI with a free hand, no trip of ours, no gear order, room to carry the item); whether it is busy is the
        /// board's (its lease order). The Errand lease of 2.21 (Leases.Request) is gone: the trip is the job's run.
        /// </summary>
        private static bool Fits(Character c, Item item)
        {
            if (c == null || c.Removed || c.IsDead || !c.IsBot || !Config.IsManagedBot(c)) { return false; }
            if (c.CurrentHull == null || !HomeScope.IsAtHome(c)) { return false; }
            if (c.AIController is not HumanAIController ai || c.Inventory is not CharacterInventory inv || c.LockHands || !WorldState.HasHands(c, both: false)) { return false; }
            if (TripOf(c) != null || DivingGear.OrderKeepsGear(ai.ObjectiveManager)) { return false; }
            if (item == null || item.GetRootInventoryOwner() == c) { return true; }
            return inv.IsAnySlotAvailable(item) || c.HeldItems.All(h => h == null || (h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h)));
        }
    }
}
