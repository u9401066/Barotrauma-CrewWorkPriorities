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
        internal static double StayAge => stay.On ? Timing.TotalTime - stay.Since : 0;

        /// <summary>The surplus rule would let this item go to the station now (the smoke check asks it about real items).</summary>
        internal static bool SurplusMay(Item item) => MayMove(item, Timing.TotalTime);

        /// <summary>The items the open carries hold, with their task (surplus, spares, tidy) and their bot (null: offered, not granted).</summary>
        internal static IEnumerable<(HomeTask Task, Item Item, Character Bot)> Carried =>
            carries.Values.SelectMany(c => c.Items.Select(i => (c.Task, i, c.Bot)));

        /// <summary>Bots putting station things down on the departure recall now.</summary>
        internal static int PuttingDown => putDowns.Count;
    }
}
