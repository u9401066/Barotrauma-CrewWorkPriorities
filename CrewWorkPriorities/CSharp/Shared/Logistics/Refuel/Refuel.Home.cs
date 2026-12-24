using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.22.1 (母港自主): what the station's spares and the home backlog read from the machine upkeep: how many station
    /// machines of each kind there are and what they use up (<see cref="Harbor"/>'s wants), and how many station machines still wait for their leave top-up.
    /// Read-only accessors; the swaps themselves are unchanged.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>Station machines below their leave level that the upkeep looks after (set each second in Update).</summary>
        private static ref int topUpLeft => ref Mine.topUpLeft;

        /// <summary>
        /// 2.27.0: what the station's machines of this kind use up: how many there are, their measured burn together (% a second), those
        /// with none measured, the units a world step takes from them while the station is alone, and the units in them now.
        /// </summary>
        internal static (int Machines, float Burn, int Unknown, float Alone, float Held) StationBurn(bool oxygen)
        {
            (int Machines, float Burn, int Unknown, float Alone, float Held) all = default;
            for (int i = 0; i < machines.Count; i++)
            {
                var m = machines[i];
                if (m.Place != HomePlace.Station || m.Oxygen != oxygen || m.Item.Removed || m.Container.Inventory == null) { continue; }
                all.Machines++;
                if (m.Rate > MinRate) { all.Burn += m.Rate; } else { all.Unknown++; }
                all.Alone += HomeNeeds.UsesAlone(m.Item.Prefab);
                all.Held += FuelLevel(m, out _) / 100f;
            }
            return all;
        }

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

        /// <summary>One kind of the station's refuelable machines as the household list shows it (2.23.0).</summary>
        internal struct StationBrief
        {
            /// <summary>Working machines of the kind, the empty ones, and the ones due for a swap (the empty ones included).</summary>
            public int Machines, Empty, Due;
            /// <summary>The lowest level among them (%).</summary>
            public float Lowest;
            /// <summary>Someone is on the way with a fresh one (null: nobody).</summary>
            public Character Hand;
            /// <summary>Every due machine nobody is on the way to has a spare that may be taken.</summary>
            public bool Spare;
            /// <summary>The station's usable spares, and their name.</summary>
            public int Spares;
            public string Name;
            /// <summary>Minutes the kind runs on what is in the machines and those spares (NaN: no burn measured yet).</summary>
            public float Minutes;
        }

        /// <summary>
        /// The station's machines of one kind now (2.23.0, the household list and the station power). Nothing is measured
        /// anew; an empty answer with the upkeep off (then nobody swaps, and the list says so by itself).
        /// </summary>
        internal static StationBrief Brief(bool oxygen, double now)
        {
            var b = new StationBrief { Lowest = 100f, Spare = true, Name = oxygen ? "氧氣瓶" : "燃料", Minutes = float.NaN };
            float held = 0f, rate = 0f;
            foreach (var m in machines)
            {
                if (m.Place != HomePlace.Station || m.Oxygen != oxygen || m.Item.Removed || m.Container.Inventory == null || m.Item.Condition <= 0f) { continue; }
                float level = FuelLevel(m, out _);
                b.Machines++;
                b.Lowest = System.Math.Min(b.Lowest, level);
                if (level <= 0f) { b.Empty++; }
                held += level;
                if (m.Rate > MinRate) { rate = System.Math.Max(rate, m.Rate); }
                if (!DueNow(m, level, SecondsLeft(level, m.Rate), AirFailingOn(m.Sub))) { continue; }
                b.Due++;
                if (TripOf(m) is Job trip) { b.Hand ??= trip.Bot; }
                else if (!Settings.Station || PickSpare(m, null, level, NeedOf(AirFailingOn(m.Sub) && PeopleOn(m.Sub)), now) == null) { b.Spare = false; }
            }
            if (b.Machines == 0) { return b; }
            var own = SparesFor(HomePlace.Station, oxygen, now);
            b.Spares = own.Count;
            b.Name = MostName(own, b.Name);
            foreach (var item in own) { held += item.ConditionPercentage; }
            if (rate > MinRate) { b.Minutes = held / (rate * b.Machines) / 60f; }
            return b;
        }

        /// <summary>The home backlog: station machines still below their leave level (0 when none, or the upkeep is off).</summary>
        internal static int TopUpLeft => topUpLeft;
    }
}
