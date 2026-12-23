using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Which jobs the crew covers (profiles and orders), and which conditions hold.</summary>
    internal static partial class WorldState
    {
        // order -> covered for every option / order -> covered for at least one option / "order:option"
        private static HashSet<Identifier> coveredAll => Mine.coveredAll;
        private static HashSet<Identifier> coveredSome => Mine.coveredSome;
        private static HashSet<string> coveredKeys => Mine.coveredKeys;
        /// <summary>The orders covered by somebody who can turn to a repair now (<see cref="MayRepairNow"/>).</summary>
        private static HashSet<Identifier> coveredNow => Mine.coveredNow;

        /// <summary>The crew was looked at this round: every look notes since when the sub is undocked.</summary>
        private static bool Looked => !double.IsNaN(undockedSince);

        private static void Cover(Identifier order, Identifier option, bool now)
        {
            if (order.IsEmpty) { return; }
            coveredSome.Add(order);
            if (now) { coveredNow.Add(order); }
            if (option.IsEmpty) { coveredAll.Add(order); }
            else { coveredKeys.Add($"{order}:{option}"); }
        }

        private static readonly Identifier RepairSystems = "repairsystems".ToIdentifier();
        private static readonly Identifier RepairMechanical = "repairmechanical".ToIdentifier();
        private static readonly Identifier RepairElectrical = "repairelectrical".ToIdentifier();

        /// <summary>
        /// Some available bot has this work. Before the round's first look nobody is known to be missing, so no gap is filled: the extra
        /// objectives would stay with the bots that re-rank in that eighth of a second, for the whole round and with nothing to do.
        /// </summary>
        public static bool IsCovered(TaskEntry entry)
        {
            if (!Looked) { return true; }
            if (coveredAll.Contains(entry.Order)) { return true; }
            // A mechanic plus an engineer together cover "repair everything".
            if (entry.Order == RepairSystems && coveredAll.Contains(RepairMechanical) && coveredAll.Contains(RepairElectrical)) { return true; }
            return entry.Option.IsEmpty ? coveredSome.Contains(entry.Order) : coveredKeys.Contains($"{entry.Order}:{entry.Option}");
        }

        /// <summary>
        /// Somebody who can turn to a repair now has this kind of repairs (profile, job or player order), whatever the option. Before the round's
        /// first look yes, as in <see cref="IsCovered"/>: a mechanic told that there is no electrician would take the electrical work, and keep
        /// the device he began (TaskSpawner.HelpOther).
        /// </summary>
        public static bool CoversRepair(Identifier order) => !Looked || coveredNow.Contains(order);

        /// <summary>
        /// This bot can turn to a repair now: available, in a room, and under no order but one to repair (a resting order has priority 0). The
        /// only mechanic out mining on an order still counted as the one for the oxygen generator, and it ran down to 8 % with four hands idle
        /// (12-24). The other tasks' coverage (<see cref="IsCovered"/>) doesn't ask this.
        /// </summary>
        internal static bool MayRepairNow(Character c, AIObjectiveManager manager) =>
            IsAvailable(c) && c.CurrentHull != null && (manager.CurrentOrder is not AIObjective order || order is AIObjectiveRepairItems || order.Priority <= 0f);

        public static bool Holds(Cond when)
        {
            if (when == Cond.None) { return true; }
            if (when.HasFlag(Cond.Combat) && !InCombat) { return false; }
            if (when.HasFlag(Cond.Peace) && InCombat) { return false; }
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
