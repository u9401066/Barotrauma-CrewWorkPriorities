using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Where a flagged need may take from: the 2.20.6 ownership boundary on top of the sub's own restock sources.</summary>
    internal static partial class Loadout
    {
        /// <summary>
        /// A source for a flagged need (2.20.6): what <see cref="IsRestockSource(Item, Character)"/> allows within one home
        /// place, and across places only by <see cref="HomeScope.MayDraw"/>: a rescue (a tank or mask for someone
        /// suffocating, medicine for a waiting patient, the blood bank's emergency) even from the source's reserve, a
        /// critical need (air for an occupied room, ammo while boarded at home, sealing a breach into an occupied room) only
        /// above <paramref name="sourceReserve"/> (<paramref name="sourceLeft"/>: how many the source place has of the kind),
        /// and only while the consumer has nothing usable (as <see cref="HomeScope.MayDraw"/> says). Never banned, stolen or in
        /// someone else's hands. The plain overload stays the normal need: the sub's own, and only the sub's.
        /// </summary>
        internal static bool IsRestockSource(Item item, Character character, DrawNeed need, HomePlace consumer, int sourceLeft, int sourceReserve, bool consumerHasUsable)
        {
            if (item == null || item.Removed || HomeScope.NotOurs(item) || character == null || ItemBans.Banned(item.Prefab)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != character) { return false; }
            var lying = HomeScope.PlaceOf(item.Submarine ?? root?.Submarine);
            if (lying == HomePlace.Away) { return false; }
            // Its record (a sub tank left in the station is still the sub's), else where it lies.
            var source = HomeScope.Origin(item, quiet: true);
            if (source == HomePlace.Away) { source = lying; }
            return HomeScope.MayDraw(source, consumer, need, sourceLeft, sourceReserve, consumerHasUsable);
        }
    }
}
