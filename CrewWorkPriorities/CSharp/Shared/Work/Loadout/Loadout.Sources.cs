using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Where a flagged need may take from: the 2.20.6 ownership boundary on top of the sub's own restock sources.</summary>
    internal static partial class Loadout
    {
        /// <summary>
        /// 2.26.2 (&lt;HomeFixes stationgear&gt;): our own station gives this thing to the crew for good, now (<see cref="HomeScope.Supplying"/>):
        /// it lies on its floor or in a cabinet there, in nobody's hands, in no machine or gear, not to be scrapped or sold, not a diving
        /// suit or mask (those stay for whoever is in the station, <see cref="HomeScope.MayWear(HomePlace, HomePlace)"/>), and the dock's
        /// gate lets it go (<see cref="DockGate"/>: not a resident's, not what a player put there this stay, above what the station keeps of its kind). No reserve for clothes, armour and bags, nor for a better tool (<paramref name="exchange"/>):
        /// the old one comes back in its place. The sub's own things left there are the crew's anyway.
        /// </summary>
        internal static bool StationGives(Item item, bool exchange = false)
        {
            if (!HomeScope.Supplying || item == null || item.Removed || (item.Submarine != null && item.Submarine != HomeScope.Station)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character || (item.Submarine ?? root?.Submarine) != HomeScope.Station || item.CurrentHull == null) { return false; }
            if (HomeScope.NotOurs(item) || ItemBans.Banned(item.Prefab) || Item.DeconstructItems.Contains(item) || Storage.InSalePile(item) || DivingGear.IsDivingGear(item)) { return false; }
            if (!Storage.HoldsSpares(item.Container)) { return false; }
            bool any = exchange || HomeScope.Origin(item, quiet: true) != HomePlace.Station || Outfit.SlotOf(item) != null;
            return DockGate.May(item, HomePlace.Sub, DrawNeed.Restock, out _, any ? int.MaxValue : StationLeft(item));
        }

        /// <summary>
        /// <see cref="StockTargets.StationLeft"/>, the same for every piece of a kind, looked up once a second (and anew after a pick):
        /// for a cutter's tank each of the 500 oxygen tanks of a full station went through all 500.
        /// </summary>
        private static int StationLeft(Item item)
        {
            double now = GameClock.Now;
            if (!stationSpares.TryGetValue(item.Prefab, out var known) || now < known.At || now - known.At >= 1.0)
            {
                stationSpares[item.Prefab] = known = (now, StockTargets.StationLeft(item));
            }
            return known.Left;
        }

        private static Dictionary<ItemPrefab, (double At, int Left)> stationSpares => Mine.stationSpares;

        /// <summary>
        /// The bot may go for this very item: <see cref="IsRestockSource(Item, Character)"/>, or one our station gives, also from
        /// aboard while the sub can spare the bot (<see cref="HomeScope.Supplies"/>): a fetch of one given item walks across the dock.
        /// </summary>
        internal static bool MayFetch(Item item, Character character, bool exchange = false) =>
            IsRestockSource(item, character) || (HomeScope.Supplies(character) && StationGives(item, exchange));

        /// <summary>
        /// A source for an ordinary need of the home place <paramref name="place"/>: its own things only (by their record: a sub tank left
        /// in the station is still the sub's), never banned, stolen or in someone else's hands.
        /// </summary>
        internal static bool IsSourceOf(HomePlace place, Item item, Character character)
        {
            if (item == null || item.Removed || HomeScope.NotOurs(item) || character == null || ItemBans.Banned(item.Prefab)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character holder && holder != character) { return false; }
            var lying = HomeScope.PlaceOf(item.Submarine ?? root?.Submarine);
            if (lying == HomePlace.Away) { return false; }
            var source = HomeScope.Origin(item, quiet: true);
            return (source == HomePlace.Away ? lying : source) == place;
        }
    }
}
