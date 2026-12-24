using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Where a flagged need may take from: the 2.20.6 ownership boundary on top of the sub's own restock sources.</summary>
    internal static partial class Loadout
    {
        /// <summary>
        /// 2.26.2 (&lt;HomeFixes stationgear&gt;): our own station gives this thing to the crew for good, now (<see cref="HomeScope.Supplying"/>):
        /// it lies on its floor or in a cabinet there, in nobody's hands, in no machine or gear and no cabinet a player set
        /// (cwp_storage home, "!櫃子"), not a resident's, not touched by a player lately (TakeGate), not to be scrapped or sold, not a diving
        /// suit or mask (those stay for whoever is in the station, <see cref="HomeScope.MayWear(HomePlace, HomePlace)"/>), and above
        /// what the station keeps of its kind. No reserve for clothes, armour and bags, nor for a better tool (<paramref name="exchange"/>):
        /// the old one comes back in its place. The sub's own things left there are the crew's anyway.
        /// </summary>
        internal static bool StationGives(Item item, bool exchange = false)
        {
            if (!HomeScope.Supplying || item == null || item.Removed || (item.Submarine != null && item.Submarine != HomeScope.Station)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character || (item.Submarine ?? root?.Submarine) != HomeScope.Station || item.CurrentHull == null) { return false; }
            if (HomeScope.NotOurs(item) || ItemBans.Banned(item.Prefab) || Item.DeconstructItems.Contains(item) || Storage.InSalePile(item) || DivingGear.IsDivingGear(item)) { return false; }
            var box = item.Container;
            if (!Storage.HoldsSpares(box) || Storage.PlayerHome(box) || Storage.PlayerHome(item.RootContainer) || TakeGate.Judge(item) != PlayerFirstVerdict.Free) { return false; }
            return exchange || HomeScope.Origin(item, quiet: true) != HomePlace.Station || Outfit.SlotOf(item) != null || StationSpares(item);
        }

        /// <summary>
        /// <see cref="StockTargets.StationSpares"/>, the same for every piece of a kind, looked up once a second (and anew after a pick):
        /// for a cutter's tank each of the 500 oxygen tanks of a full station went through all 500.
        /// </summary>
        private static bool StationSpares(Item item)
        {
            double now = GameClock.Now;
            if (!stationSpares.TryGetValue(item.Prefab, out var known) || now < known.At || now - known.At >= 1.0)
            {
                stationSpares[item.Prefab] = known = (now, StockTargets.StationSpares(item));
            }
            return known.Yes;
        }

        private static Dictionary<ItemPrefab, (double At, bool Yes)> stationSpares => Mine.stationSpares;

        /// <summary>
        /// The bot may go for this very item: <see cref="IsRestockSource(Item, Character)"/>, or one our station gives, also from
        /// aboard while the sub can spare the bot (<see cref="HomeScope.Supplies"/>): a fetch of one given item walks across the dock.
        /// </summary>
        internal static bool MayFetch(Item item, Character character, bool exchange = false) =>
            IsRestockSource(item, character) || (HomeScope.Supplies(character) && StationGives(item, exchange));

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
