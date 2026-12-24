using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Read-only views of the station's state for the live check (DevTest.HarborSmoke) and the reports.</summary>
    internal static partial class Harbor
    {
        /// <summary>A stay is on (docked at our station since the last undocking).</summary>
        internal static bool InStay => stay.On;

        /// <summary>Game seconds since this stay began (0 when no stay).</summary>
        internal static double StayAge => stay.On ? GameClock.Now - stay.Since : 0;

        /// <summary>Game seconds at which this stay began (no stay: ever).</summary>
        internal static double StaySince => stay.On ? stay.Since : double.NegativeInfinity;

        /// <summary>The balance would let this item cross the dock now (the smoke check asks it about real items).</summary>
        internal static bool MayCross(Item item) => MayGive(item, HomeScope.PlaceOf(item.Submarine) == HomePlace.Station ? HomePlace.Sub : HomePlace.Station, GameClock.Now, out _);

        /// <summary>The items the open carries hold, with their task (to the station, aboard, tidy) and their bot (null: offered, not granted).</summary>
        internal static IEnumerable<(HomeTask Task, Item Item, Character Bot)> Carried =>
            carries.Values.SelectMany(c => c.Items.Select(i => (c.Task, i, c.Bot)));

        /// <summary>2.22.6.1 (H4, the live check): the carry offered under this key is run by this bot now.</summary>
        internal static bool CarriedBy(WorkKey key, Character bot) => bot != null && carries.TryGetValue(key, out var c) && c.Bot == bot;

        /// <summary>The oxygen sources the station's machines and its reserve want.</summary>
        internal static int StationAirWant => StationWant(stationAir);

        /// <summary>Bots putting station things down on the departure recall now.</summary>
        internal static int PuttingDown => putDowns.Count;
    }
}
