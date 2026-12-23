// 2.26.0 (F4): who can open what a request needs. On 12-23 two bots went for the two empty magazines in a safe of the armoury
// that one bot of ten can open, and the player heard "the magazines are gone"; two more lay in the open cabinet beside it.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Locks on the way of a request: a stack counts only while somebody at home can open its container, and goes to one who can.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The managed bots at home who could fetch something.</summary>
        private static List<Character> Hands() =>
            Character.CharacterList.Where(c => Config.IsManagedBot(c) && !c.IsIncapacitated && HomeScope.IsAtHome(c)).ToList();

        /// <summary>How many of them can take the stack out of where it lies.</summary>
        private static int Openers(Item item, List<Character> hands) => hands.Count(c => !Armory.IsLocked(item, c));

        /// <summary>Whoever can open the one can open the other, so one bot can bring both: only such stacks make one load.</summary>
        private static bool SameKeys(Item a, Item b, List<Character> hands) =>
            a.Container == b.Container || hands.All(c => Armory.IsLocked(a, c) == Armory.IsLocked(b, c));

        /// <summary>The name of the cabinet a stack is locked in.</summary>
        private static string LockedIn(Item item) => (item.RootContainer ?? item.Container)?.Name ?? "";

        /// <summary>Some stack of the load is locked away from this bot (not one it has already).</summary>
        private static bool LockedFor(Load load, Character bot)
        {
            Item open = null;
            foreach (var item in load.Items)
            {
                // One look per container: its stacks share the lock.
                if (item.Removed || (open != null && item.Container == open) || item.GetRootInventoryOwner() == bot) { continue; }
                if (Armory.IsLocked(item, bot)) { return true; }
                open = item.Container;
            }
            return false;
        }

        /// <summary>The thing is still there, on nobody.</summary>
        private static bool Lies(Item item) => !item.Removed && item.GetRootInventoryOwner() is not Character;
    }
}
