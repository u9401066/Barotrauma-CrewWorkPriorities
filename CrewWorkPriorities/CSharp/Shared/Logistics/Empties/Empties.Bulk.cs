// 2.23.0 K4 (SPEC-2.23.0 §4). BulkHaul asks the empties for what they already decide (the exit, who is free, what is claimed), so
// no rule of theirs exists twice; the haul only carries.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K4): what the hauls by crate share with the empties routine.</summary>
    internal static partial class Empties
    {
        /// <summary>The routine's own gate: peace, no crisis, nobody boarding, no fight.</summary>
        internal static bool Peaceful => Peace();

        /// <summary>2.26.2: a haul is done and there may be more of its kind: the next round soon, not in ten minutes.</summary>
        internal static void LookAgain(double now)
        {
            lookAgain = pass != null;
            nextRun = System.Math.Min(nextRun, now + FirstRun / 3.0);
        }

        /// <summary>A haul ended while a round was under way: the next one follows soon.</summary>
        private static ref bool lookAgain => ref Mine.lookAgain;

        /// <summary>2.26.2: the piece may go into the deconstructor: whose it is allows it, and no machine refused it lately.</summary>
        internal static bool MayScrap(Item item) =>
            (HomeScope.MaySalvage(HomeScope.SalvageOrigin(item)) || StationSpent(item)) && !(scrapHeld.TryGetValue(item, out var held) && GameClock.Now < held.Until);

        /// <summary>Everything a planner, a trip or another bot already counts on.</summary>
        internal static HashSet<Item> TakenNow() => Taken();

        /// <summary>The bot a plan for something lying there is made for (the board decides who goes).</summary>
        internal static Character AnyHand(Item near) => PickBot(near, null);

        /// <summary>Someone other than <paramref name="except"/> has the machine selected.</summary>
        internal static Character AtMachine(Item machine, Character except) => UsingMachine(machine, except);

        /// <summary>
        /// Can carry a crate now: two free hands or things in them that go into a pocket, at home, no gear order, no trip of ours;
        /// <paramref name="ofCrew"/> false: a resident of the station (StationHands asked the rest).
        /// </summary>
        internal static bool HandsForCrate(Character c, bool ofCrew = true)
        {
            if (ofCrew ? !Fits(c, null) : c?.Inventory == null) { return false; }
            if (c.LockHands || !WorldState.HasHands(c, both: true) || c.Inventory is not CharacterInventory inv) { return false; }
            var held = c.HeldItems.Where(h => h != null).Distinct().ToList();
            return held.Count <= FreeSlots(c) && held.All(h => h.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(h));
        }

        /// <summary>What a load left in a deconstructor's output is taken to storage like a recycled batch (CollectMade).</summary>
        internal static void StowOutput(IEnumerable<Item> items, double now)
        {
            foreach (var item in items)
            {
                if (!item.Removed && !made.ContainsKey(item)) { made[item] = now; }
            }
        }
    }
}
