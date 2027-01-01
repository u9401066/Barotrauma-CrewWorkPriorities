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
    /// of it goes back the way it was. 2.21.3: taking a worn item off into a cabinet (the combat loadout's change back) the
    /// same way, and a snapshot around both: anything that was on the bot and ends up off it is put back and reported (IB1).
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>2.21.3: what the last swap moved out of the old pockets (item, from, to), for the combat record.</summary>
        internal static List<(Item Item, ItemInventory From, ItemInventory To)> LastPockets => Mine.LastPockets;

        /// <summary>Wears the target in the slot; the old item goes where the new one was (else the backpack). Null on success.</summary>
        internal static string PutOn(Character character, Item target, InvSlotType slot, out Item old)
        {
            var before = Snapshot(character, target, character.Inventory?.GetItemInLimbSlot(slot));
            var known = CarryLedger.Remember(character);
            string failure = PutOnNow(character, target, slot, out old);
            // 2.26.2: back on after a try at the cabinet: still the player's gift it was.
            if (failure != null) { known(); }
            Conserve(character, before);
            return failure;
        }

        /// <summary>
        /// 2.21.3: takes what the bot wears in the slot off into <paramref name="into"/> (its pockets emptied into the bot's other
        /// bags and backpack first; never diving gear). Atomic: if the cabinet doesn't take it, the pockets go back. Null on success.
        /// </summary>
        internal static string TakeOffInto(Character character, InvSlotType slot, ItemInventory into, out Item off)
        {
            off = character?.Inventory?.GetItemInLimbSlot(slot);
            if (off == null) { return "格子是空的"; }
            if (into == null) { return "沒有櫃子"; }
            if (DivingGear.IsDivingGear(off)) { return "潛水裝不脫"; }
            var before = Snapshot(character, off, null);
            LastPockets.Clear();
            List<(Item, ItemInventory)> moved = null;
            string failure = null;
            if (HasContents(off) && !MoveContents(character, off, null, out moved)) { failure = "口袋裡的東西放不下"; }
            else if (!into.TryPutItem(off, character))
            {
                Restore(character, moved);
                failure = "櫃子放不下";
            }
            Conserve(character, before);
            return failure;
        }

        /// <summary>What is on the bot now, the garments of the swap left out (their pockets in).</summary>
        private static List<Item> Snapshot(Character character, Item a, Item b) =>
            character?.Inventory?.FindAllItems(i => i != a && i != b, recursive: true) ?? new List<Item>();

        /// <summary>
        /// Everything of the snapshot that ended up off the bot (and wasn't used up) goes back into its backpack if it can;
        /// each one is reported (CombatGear.NoteStray: the conservation counter, M-B3).
        /// </summary>
        private static void Conserve(Character character, List<Item> before)
        {
            if (before == null || before.Count == 0 || character?.Inventory == null) { return; }
            foreach (var item in before)
            {
                if (item.Removed || item.GetRootInventoryOwner() == character) { continue; }
                string where = item.ParentInventory == null ? "地上" : (item.ParentInventory as ItemInventory)?.Container?.Item?.Name ?? "別處";
                // Put back (the combat loadout; 2.22.9: gearfixes.combatgear retired, always on).
                bool back = character.Inventory.TryPutItem(item, character, CharacterInventory.AnySlot);
                CombatGear.NoteStray(character, item, where, back);
            }
        }

        /// <summary>The swap of <see cref="PutOn"/> (without the snapshot).</summary>
        private static string PutOnNow(Character character, Item target, InvSlotType slot, out Item old)
        {
            LastPockets.Clear();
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
                !(box != null && SwapThroughBox(character, inv, box, target, old)) &&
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

        /// <summary>
        /// 2.21.3 review: a full cabinet and an old garment that fits no backpack slot (an Enhanced Armaments vest going back
        /// where the everyday uniform waits): the new one leaves the cabinet first, into a free backpack slot, and the old one
        /// takes its place. False (nothing moved): no free slot, or the cabinet still won't take it.
        /// </summary>
        private static bool SwapThroughBox(Character character, CharacterInventory inv, ItemInventory box, Item target, Item old)
        {
            if (box.CanBePut(old) || !inv.TryPutItem(target, character, CharacterInventory.AnySlot)) { return false; }
            if (box.TryPutItem(old, character)) { return true; }
            box.TryPutItem(target, character);
            return false;
        }

        /// <summary>Something is in one of the item's containers.</summary>
        internal static bool HasContents(Item item) =>
            item != null && item.GetComponents<ItemContainer>().Any(c => c.Inventory != null && !c.Inventory.IsEmpty());

        /// <summary>
        /// Moves everything out of the old item's containers: into the new item (what it takes), the bot's other bags, the
        /// backpack slots. If something doesn't fit, everything moved goes back and false is returned.
        /// </summary>
        private static bool MoveContents(Character character, Item from, Item to, out List<(Item, ItemInventory)> moved)
        {
            var inv = character.Inventory;
            moved = new List<(Item, ItemInventory)>();
            var into = to == null ? new List<ItemInventory>() : to.GetComponents<ItemContainer>().Where(Open).Select(c => c.Inventory).ToList();
            if (inv is CharacterInventory worn)
            {
                into.AddRange(Pockets.Bags(character, worn).Where(b => SeparatePocket(b.Item, from, to)).Select(b => b.Inventory));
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
                        LastPockets.Add((item, container.Inventory, item.ParentInventory as ItemInventory));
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
            LastPockets.Clear();
            if (moved == null) { return; }
            foreach (var (item, back) in moved)
            {
                if (!item.Removed && item.ParentInventory != back) { back.TryPutItem(item, character); }
            }
        }
    }
}
