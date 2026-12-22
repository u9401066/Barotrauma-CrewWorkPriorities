using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which jobs the crew covers (profiles and orders), and which conditions hold.</summary>
    internal static partial class WorldState
    {
        // order -> covered for every option / order -> covered for at least one option / "order:option"
        private static readonly HashSet<Identifier> coveredAll = new HashSet<Identifier>();
        private static readonly HashSet<Identifier> coveredSome = new HashSet<Identifier>();
        private static readonly HashSet<string> coveredKeys = new HashSet<string>();

        private static void Cover(Identifier order, Identifier option)
        {
            if (order.IsEmpty) { return; }
            coveredSome.Add(order);
            if (option.IsEmpty) { coveredAll.Add(order); }
            else { coveredKeys.Add($"{order}:{option}"); }
        }

        private static readonly Identifier RepairSystems = "repairsystems".ToIdentifier();
        private static readonly Identifier RepairMechanical = "repairmechanical".ToIdentifier();
        private static readonly Identifier RepairElectrical = "repairelectrical".ToIdentifier();

        public static bool IsCovered(TaskEntry entry)
        {
            if (coveredAll.Contains(entry.Order)) { return true; }
            // A mechanic plus an engineer together cover "repair everything".
            if (entry.Order == RepairSystems && coveredAll.Contains(RepairMechanical) && coveredAll.Contains(RepairElectrical)) { return true; }
            return entry.Option.IsEmpty ? coveredSome.Contains(entry.Order) : coveredKeys.Contains($"{entry.Order}:{entry.Option}");
        }

        /// <summary>Some available bot is assigned this order (profile, job or player order), whatever the option.</summary>
        public static bool Covers(Identifier order) => coveredSome.Contains(order);

        public static bool Holds(Cond when)
        {
            if (when == Cond.None) { return true; }
            if (when.HasFlag(Cond.Combat) && !InCombat) { return false; }
            // 2.23.0 (<HomeFixes stationdefence>): no peace while our station is under attack or being cleared, also with the enemy still
            // outside and no gun firing (InCombat false): every trip and task that waits for peace stops here.
            if (when.HasFlag(Cond.Peace) && (InCombat || StationAlarm.On)) { return false; }
            if (when.HasFlag(Cond.Docked) && !Docked) { return false; }
            if (when.HasFlag(Cond.Undocked) && Docked) { return false; }
            if (when.HasFlag(Cond.Outpost) && !AtOutpost) { return false; }
            if (when.HasFlag(Cond.NonOutpost) && AtOutpost) { return false; }
            if (when.HasFlag(Cond.Home) && !AtHome) { return false; }
            if (when.HasFlag(Cond.Boarded) && !Boarded) { return false; }
            if (when.HasFlag(Cond.NotBoarded) && Boarded) { return false; }
            return true;
        }
    }
}
