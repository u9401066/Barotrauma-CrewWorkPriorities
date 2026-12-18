using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What the upkeep round notes in a room it is in: devices below vanilla's threshold (the walker sees them, so the crew
    /// knows and vanilla's repair gets its report), worn ones the overhaul may take, leaks, home's machines running low
    /// (the machine upkeep tends them; the round says so), and spent oxygen tanks lying about. Nothing here acts: each
    /// finding belongs to the feature that owns it.
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>The room is seen: its findings go into the round, the overhaul may look there, and on to the next.</summary>
        private static void Visit(Walk w, Hull room, double now)
        {
            if (!w.Due.Remove(room)) { return; }
            seenRooms.Add(room);
            // 2.22.5 (K4, survey): when the round saw it (recovery's Survey item), and a room asked first counted.
            visitedAt[room] = now;
            if (w.First.Remove(room)) { FirstVisited++; }
            roomsSeen++;
            if (HomeScope.PlaceOf(room.Submarine) == HomePlace.Station) { w.StationRooms++; } else { w.SubRooms++; }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || item.CurrentHull != room || WorldState.IsDecor(item) || !item.Repairables.Any()) { continue; }
                if (!OnlyOverhaul(item)) { w.Broken.Add(item.Name); }
                else if (Settings.Overhaul > 0f && item.ConditionPercentage < Settings.Overhaul) { w.Worn++; }
            }
            foreach (var gap in Gap.GapList)
            {
                if (gap.Removed || !(ShipFacts.IsLeak(gap) || ShipFacts.IsLeakAt(gap, HomePlace.Station))) { continue; }
                if (gap.FlowTargetHull == room || gap.linkedTo.Contains(room)) { w.Leaks++; }
            }
            foreach (var (machine, level, due) in Refuel.MachinesIn(room))
            {
                if (due) { w.LowMachines.Add($"{machine.Name} {level:0}%"); }
            }
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || item.CurrentHull != room || item.GetRootInventoryOwner() is Character || item.Condition > 0f) { continue; }
                if (Storage.IsRefillable(item, out bool battery) && !battery && item.Container?.HasTag("refuelableitem".ToIdentifier()) != true) { w.Empties++; }
            }
            if (walk == w && w.Target == room) { NextRoom(w); }
        }
    }
}
