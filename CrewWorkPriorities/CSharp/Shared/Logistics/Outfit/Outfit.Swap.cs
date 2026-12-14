using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The swap itself, at the cabinet: what was in the old item's pockets goes over first (into the new one, the bot's other
    /// bags, then its backpack slots; 2.21.1: from any worn item, a uniform's or vest's pockets too, every container of it),
    /// the old item goes where the new one was (else into the backpack), the new one goes on. If anything doesn't fit, all
    /// of it goes back the way it was.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>Wears the target in the slot; the old item goes where the new one was (else the backpack). Null on success.</summary>
        internal static string PutOn(Character character, Item target, InvSlotType slot, out Item old)
        {
            var inv = character.Inventory;
            old = inv?.GetItemInLimbSlot(slot);
            if (inv == null || character.AIController is not HumanAIController ai) { return "無法操作"; }
            if (old == target) { return null; }
            var slots = new List<InvSlotType> { slot };
            // What's in the old one goes over before it comes off; if the swap then fails, it all goes back.
            List<(Item, ItemInventory)> moved = null;
            if (HasContents(old) && !MoveContents(character, old, target, out moved)) { return "舊的口袋裡的東西放不下"; }
            if (target.GetRootInventoryOwner() == character)
            {
                // Already carried: swap places like a player dragging it onto the slot.
                if (ai.TakeItem(target, inv, equip: true, wear: true, dropOtherIfCannotMove: false, allowSwapping: true, storeUnequipped: false) &&
                    inv.GetItemInLimbSlot(slot) == target)
                {
                    return null;
                }
                Restore(character, moved);
                return "穿不上";
            }
            var box = target.ParentInventory as ItemInventory;
            if (old != null && !(box != null && box.TryPutItem(old, character)) && !inv.TryPutItem(old, character, CharacterInventory.AnySlot) &&
                !(CarryLedger.FreeSlot(character, target, old) && (old.ParentInventory != inv || inv.TryPutItem(old, character, CharacterInventory.AnySlot))))
            {
                Restore(character, moved);
                return "舊的沒地方放";
            }
            if (inv.TryPutItem(target, character, slots) && inv.GetItemInLimbSlot(slot) == target)
            {
                // Room freed where the new one was: the old one goes there instead of staying in the backpack.
                if (old != null && box != null && old.ParentInventory == inv) { box.TryPutItem(old, character); }
                return null;
            }
            if (old != null && !old.Removed) { inv.TryPutItem(old, character, slots); }
            Restore(character, moved);
            return "穿不上";
        }

        /// <summary>Something is in one of the item's containers.</summary>
        private static bool HasContents(Item item) =>
            item != null && item.GetComponents<ItemContainer>().Any(c => c.Inventory != null && !c.Inventory.IsEmpty());

        /// <summary>
        /// Moves everything out of the old item's containers: into the new item (what it takes), the bot's other bags, the
        /// backpack slots. If something doesn't fit, everything moved goes back and false is returned.
        /// </summary>
        private static bool MoveContents(Character character, Item from, Item to, out List<(Item, ItemInventory)> moved)
        {
            var inv = character.Inventory;
            moved = new List<(Item, ItemInventory)>();
            var into = to.GetComponents<ItemContainer>().Where(Open).Select(c => c.Inventory).ToList();
            if (inv is CharacterInventory worn)
            {
                into.AddRange(Pockets.Bags(character, worn).Where(b => b.Item != from && b.Item != to).Select(b => b.Inventory));
            }
            bool all = true;
            foreach (var container in from.GetComponents<ItemContainer>())
            {
                if (container.Inventory == null) { continue; }
                foreach (var item in container.Inventory.AllItemsMod.ToList())
                {
                    // The new one itself, carried in the old one's pocket: it comes out when it is put on.
                    if (item == to) { continue; }
                    if (into.Any(i => i.TryPutItem(item, character)) || inv.TryPutItem(item, character, CharacterInventory.AnySlot))
                    {
                        moved.Add((item, container.Inventory));
                    }
                    else { all = false; }
                }
            }
            if (all) { return true; }
            Restore(character, moved);
            moved = null;
            return false;
        }

        /// <summary>Puts what was moved out of the old item back where it was.</summary>
        private static void Restore(Character character, List<(Item, ItemInventory)> moved)
        {
            if (moved == null) { return; }
            foreach (var (item, back) in moved)
            {
                if (!item.Removed && item.ParentInventory != back) { back.TryPutItem(item, character); }
            }
        }
    }
}
