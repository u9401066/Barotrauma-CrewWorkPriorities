using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): what the station's spares and the home backlog read from the machine upkeep: how many station
    /// machines of each kind there are, how many swaps the station's machines took this round (the stay's measured use,
    /// <see cref="Harbor"/> keeps the docking's mark), and how many station machines still wait for their leave top-up.
    /// Read-only accessors; the swaps themselves are unchanged.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>Station swaps this round: [0] fuel machines, [1] oxygen machines.</summary>
        private static readonly int[] stationSwaps = new int[2];
        /// <summary>Station machines below their leave level that the upkeep looks after (set each second in Update).</summary>
        private static int topUpLeft;

        /// <summary>Round start: the counters, and the backlog's source (idempotent: the same name replaces).</summary>
        private static void ResetHome()
        {
            stationSwaps[0] = stationSwaps[1] = 0;
            topUpLeft = 0;
            HomeBacklog.Register("離家補滿", () => TopUpLeft);
        }

        /// <summary>One more swap at a station machine of this kind.</summary>
        private static void CountStationSwap(bool oxygen) => stationSwaps[oxygen ? 1 : 0]++;

        /// <summary>Swaps the station's machines of this kind took this round (Harbor subtracts the count at docking).</summary>
        internal static int StationSwaps(bool oxygen) => stationSwaps[oxygen ? 1 : 0];

        /// <summary>
        /// How many station machines of this kind the upkeep knows (listed while the station counts for life support). 2.22.10
        /// (§3.5): a loop, no allocation (the ledger's recount counts the station's machines with it, a hot path).
        /// </summary>
        internal static int StationMachines(bool oxygen)
        {
            int n = 0;
            for (int i = 0; i < machines.Count; i++)
            {
                var m = machines[i];
                if (m.Place == HomePlace.Station && m.Oxygen == oxygen && !m.Item.Removed && m.Container.Inventory != null) { n++; }
            }
            return n;
        }

        /// <summary>The upkeep lists this machine (the smoke check compares the list with the item scan).</summary>
        internal static bool Knows(Barotrauma.Item item) => item != null && machines.Any(m => m.Item == item);

        /// <summary>The station machines the upkeep lists now (the smoke check compares them with the item scan).</summary>
        internal static IEnumerable<Barotrauma.Item> StationMachineItems =>
            machines.Where(m => m.Place == HomePlace.Station && !m.Item.Removed).Select(m => m.Item);

        /// <summary>The home backlog: station machines still below their leave level (0 when none, or the upkeep is off).</summary>
        internal static int TopUpLeft => topUpLeft;
    }
}
