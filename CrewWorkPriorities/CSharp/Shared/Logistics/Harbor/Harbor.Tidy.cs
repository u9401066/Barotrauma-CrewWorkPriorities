using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站收納 (stationtidy, SPEC §7.2): the station's loose things (the floor sweep's scan of the station while docked)
    /// go to their storage homes on the station's side (Storage.HomeFor: the ownership boundary keeps them there), each a
    /// Tidy job of the Chore class: worth 3 in a doorway (in everyone's way), 1 elsewhere. A few at a time, so the board
    /// isn't flooded with a big station's clutter; the rest counts as the backlog's. Vanilla's cleanup spin is filtered
    /// at its source (FloorSweep.Harbor.cs); the empties that wait for a refill shelf the station doesn't have are not
    /// jobs, only counted once in the docked summary (Empties.WaitingInPlace).
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>Tidy jobs offered at once.</summary>
        private const int TidyOffers = 3;
        /// <summary>Within this of a door or hatch (pixels) an item is in the way.</summary>
        private const float DoorReach = 120f;

        /// <summary>Loose station items not offered yet (the backlog's part).</summary>
        private static ref int pendingTidy => ref Mine.pendingTidy;

        /// <summary>Round start.</summary>
        private static void ResetTidy() => pendingTidy = 0;

        /// <summary>Every few seconds while docked: the station's loose items as Tidy jobs, a few at a time.</summary>
        private static void StepTidy(bool docked, double now)
        {
            pendingTidy = 0;
            if (!docked) { return; }
            var loose = FloorSweep.StationLoose.Where(i => !Claimed(i) && Takeable(i, null, now) && i.ParentInventory == null && !i.Removed &&
                !Storage.KnownNoPlace(i)).ToList();
            if (loose.Count == 0) { return; }
            var station = HomeScope.Station;
            var doors = ItemScan.Of(ScanBucket.Door).Where(d => !d.Removed && d.Submarine == station).Select(d => d.WorldPosition).ToList();
            int open = carries.Values.Count(c => c.Task == HomeTask.Tidy);
            foreach (var item in loose.OrderByDescending(i => InWay(i, doors)).ThenBy(i => i.ID))
            {
                if (open >= TidyOffers)
                {
                    pendingTidy++;
                    continue;
                }
                // 2.23.1: a station item no bot may put away (every cabinet full or closed to them) is not offered (160 grants in
                // the 12-22 session ended with "開始不了").
                if (!Storage.AnyoneMayPut(item, now)) { continue; }
                var carry = new Carry
                {
                    Task = HomeTask.Tidy,
                    Key = new WorkKey(WorkKind.Restock, item.ID, (int)HomeTask.Tidy),
                    Items = new List<Item> { item },
                    Destination = (bot, it) => Storage.ContainerFor(bot, it),
                    Reown = false,
                    Label = $"哨站收納：{item.Name}",
                    Cost = bot => Storage.MayPut(bot, item, GameClock.Now) ? HullChart.Seconds(bot, item.CurrentHull) : float.PositiveInfinity,
                    Still = () => item.ParentInventory == null,
                };
                if (Offer(carry, HomeValue.OfChore(HomeTask.Tidy, InWay(item, doors) ? 3f : 1f))) { open++; }
                else { pendingTidy++; }
            }
        }

        /// <summary>It lies in a doorway or hatchway: in everyone's way.</summary>
        private static bool InWay(Item item, List<Vector2> doors) => doors.Any(d => Vector2.Distance(d, item.WorldPosition) < DoorReach);
    }
}
