// 2.22.7 (K4, SPEC-2.22.7 §3.8 W3): the one-frame swap shared by the gear swap (AIObjectiveSwap) and the machine refuel
// (AIObjectiveRefuel): the two copies of 2.20.0 and 2.20.6 made one, each caller keeping what it did with a spent unit that
// had no room on the bot (the gear swap fails, the refuel drops it so the machine still gets its fuel, as before).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The one-frame swap (W3).</summary>
    internal sealed partial class AIObjectiveSwap
    {
        /// <summary>
        /// Like a player dragging the fresh unit onto the spent one: they trade places in one frame (Inventory.TryPutItem with
        /// allowSwapping; the spent one lands where the fresh one was, so no second free slot is needed). Otherwise the spent
        /// one comes out first, into a free pocket or a bag (<see cref="Pockets.TryPack"/>); with no room, <paramref name="mayDrop"/>
        /// drops it at the bot's feet (the refuel: the machine's air comes first) or the swap fails. Then the fresh one goes in;
        /// if that fails the spent one goes back. <paramref name="spent"/> null: an empty slot, the fresh one just goes in.
        /// Null: swapped; else why not (Traditional Chinese, for the feature's log line).
        /// </summary>
        internal static string Exchange(Character character, ItemInventory inventory, Item fresh, Item spent, bool mayDrop, int? slot = null)
        {
            if (character == null || inventory == null || fresh == null) { return "東西不見了"; }
            bool Put(Item item) => slot.HasValue
                ? inventory.TryPutItem(item, slot.Value, allowSwapping: false, allowCombine: false, character)
                : inventory.TryPutItem(item, character);
            if (spent == null) { return Put(fresh) ? null : $"{fresh.Name} 放不進去"; }
            int index = inventory.FindIndex(spent);
            if (index >= 0) { inventory.TryPutItem(fresh, index, allowSwapping: true, allowCombine: false, character); }
            if (inventory.Contains(fresh)) { return null; }
            if (inventory.Contains(spent) && !(character.TryPutItemInAnySlot(spent) || Pockets.TryPack(character, spent)))
            {
                if (!mayDrop) { return "身上沒有空位放舊的"; }
                spent.Drop(character);
            }
            if (inventory.Contains(spent)) { return $"{spent.Name} 拿不出來"; }
            if (Put(fresh)) { return null; }
            if (spent.GetRootInventoryOwner() == character || spent.ParentInventory == null) { Put(spent); }
            return $"{fresh.Name} 放不進去";
        }
    }
}
