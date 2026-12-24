using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The station's spares as the restock (2.20.7, Logistics/Upkeep) sees them: per kind of station machine (its oxygen
    /// machines, its others) how many usable spares the station holds against its reserve, and which of the sub's loose
    /// spares would count there. The same lists and the same "worth it" the swaps use, so what the restock moves over is
    /// what a station swap will take.
    /// </summary>
    internal static partial class Refuel
    {
        /// <summary>One kind of the station's spares: what it has, what it keeps, and the sub's that would count there.</summary>
        internal sealed class StockLine
        {
            /// <summary>For the station's oxygen machines (else for its other machines).</summary>
            public bool Oxygen;
            /// <summary>The name most of them have ("醫用酒精").</summary>
            public string Name;
            /// <summary>Usable spares of the station's own.</summary>
            public int Have;
            /// <summary>&lt;Home reserveoxygen reservefuel&gt;.</summary>
            public int Reserve;
            /// <summary>The sub's loose spares that count for these machines (fullest first).</summary>
            public List<Item> SubSpares;
        }

        /// <summary>
        /// The station's spare lines (empty while the station isn't joined or the upkeep is off): one per kind of machine it
        /// has. Station machines are listed only while the station counts for life support.
        /// </summary>
        internal static List<StockLine> StationStock()
        {
            var lines = new List<StockLine>();
            if (!Settings.Enabled || !Settings.Station || HomeScope.Station == null || !HomeScope.Joined) { return lines; }
            double now = GameClock.Now;
            foreach (bool oxygen in new[] { true, false })
            {
                if (!machines.Any(m => m.Place == HomePlace.Station && m.Oxygen == oxygen && !m.Item.Removed)) { continue; }
                var own = SparesFor(HomePlace.Station, oxygen, now);
                var sub = SparesFor(HomePlace.Sub, oxygen, now).Where(i => i.Submarine != null && i.Submarine.IsConnectedTo(HomeScope.Station))
                    .OrderByDescending(i => i.ConditionPercentage).ToList();
                lines.Add(new StockLine
                {
                    Oxygen = oxygen,
                    Name = MostName(own.Count > 0 ? own : sub, oxygen ? "氧氣瓶" : "燃料"),
                    Have = own.Count,
                    Reserve = oxygen ? HomeScope.Settings.ReserveOxygen : HomeScope.Settings.ReserveFuel,
                    SubSpares = sub
                });
            }
            return lines;
        }

        /// <summary>
        /// 2.23.0 review (cleaning-1): the item burns in a station machine the upkeep knows, but holds too little for any of them
        /// by the swaps' own measure (<see cref="Counts"/>), so it is nobody's spare. False when no machine is known for it.
        /// </summary>
        internal static bool TooLittle(Item item)
        {
            bool fits = false;
            foreach (var m in machines)
            {
                if (m.Place != HomePlace.Station || m.Item.Removed || !Fits(m, item.Prefab)) { continue; }
                if (Counts(m, item.ConditionPercentage)) { return false; }
                fits = true;
            }
            return fits;
        }

        /// <summary>2.26.2: a station machine the upkeep knows burns this kind of item (its oxygen machines aside).</summary>
        internal static bool StationBurns(ItemPrefab prefab)
        {
            foreach (var m in machines) { if (m.Place == HomePlace.Station && !m.Oxygen && !m.Item.Removed && Fits(m, prefab)) { return true; } }
            return false;
        }

        /// <summary>A device of the kind that is refuelled at all (its tag).</summary>
        internal static bool Refuelable(Item item) => item != null && item.HasTag(RefuelableTag);

        /// <summary>
        /// 2.23.0 review (cleaning-1): this device runs on that kind of item as fuel (its own containable rules, not an oxygen
        /// machine), read from the item itself: true too while &lt;Refuel&gt; is off or leaves the station to its people.
        /// </summary>
        internal static bool RunsOn(Item machine, ItemPrefab fuel) =>
            machine != null && !machine.Removed && machine.HasTag(RefuelableTag) && FuelSlot(machine) is ItemContainer slot && !OxygenRules(slot) &&
            slot.ContainableItems.Any(r => r.AllowBotRefills && r.MatchesItem(fuel)) && !slot.ContainableItems.Any(r => !r.AllowBotRefills && r.MatchesItem(fuel));

        /// <summary>Home's machines in this room, each with its level and whether it is due (the upkeep round's finding).</summary>
        internal static List<(Item Machine, float Level, bool Due)> MachinesIn(Hull room)
        {
            var list = new List<(Item, float, bool)>();
            if (room == null) { return list; }
            foreach (var m in machines.Where(m => !m.Item.Removed && m.Item.CurrentHull == room && m.Container.Inventory != null))
            {
                float level = FuelLevel(m, out _);
                list.Add((m.Item, level, m.Item.Condition > 0f && DueNow(m, level, SecondsLeft(level, m.Rate), AirFailingOn(m.Sub))));
            }
            return list;
        }

        /// <summary>One machine as the swap rules see it now (the smoke check compares the parts with each other).</summary>
        internal sealed class MachineProbe
        {
            public Item Machine;
            public HomePlace Place;
            public bool Oxygen, Wanted, Due, TopUp, Critical;
            public float Level, Threshold, Leave;
            /// <summary>The spare a swap would take now (no bot asked), and what the check right before the swap says of it (null: wanted).</summary>
            public Item Spare;
            public string Recheck;
            /// <summary>How many of the home's loose items fit its fuel slot at all.</summary>
            public int Fitting;
            /// <summary>A swap of it is under way (its spare is spoken for).</summary>
            public bool Busy;
        }

        /// <summary>Every machine of home as the swap rules see it this second (assessing measures nothing new: the burn is kept).</summary>
        internal static List<MachineProbe> ProbeMachines()
        {
            var list = new List<MachineProbe>();
            double now = GameClock.Now;
            RefreshSpares(now);
            foreach (var m in machines.Where(m => !m.Item.Removed && m.Container.Inventory != null).ToList())
            {
                float level = FuelLevel(m, out _);
                float left = SecondsLeft(level, m.Rate);
                bool failing = AirFailingOn(m.Sub);
                bool critical = Critical(m.Oxygen, PeopleOn(m.Sub), failing, level, Threshold(m), left, Settings.Lead);
                bool due = m.Item.Condition > 0f && DueNow(m, level, left, failing);
                bool topUp = !due && m.Item.Condition > 0f && m.Place == HomePlace.Station && leaving && TopUpDue(level, Leave(m));
                var spare = due || topUp ? PickSpare(m, null, level, NeedOf(critical), now, topUp) : null;
                list.Add(new MachineProbe
                {
                    Machine = m.Item, Place = m.Place, Oxygen = m.Oxygen, Wanted = Wanted(m.Place, Settings.Station, Settings.Sub, critical), Due = due, TopUp = topUp,
                    Critical = critical, Level = level, Threshold = Threshold(m), Leave = Leave(m), Spare = spare,
                    Recheck = spare != null ? NotNeeded(m, spare, topUp) : null, Fitting = spares.Count(s => Fits(m, s.Item.Prefab)), Busy = TripOf(m) != null
                });
            }
            return list;
        }
    }
}
