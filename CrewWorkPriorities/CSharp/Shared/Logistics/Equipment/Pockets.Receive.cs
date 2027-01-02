using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Claim-aware packing and a one-item handover without touching either crew member's hands.</summary>
    internal static partial class Pockets
    {
        /// <summary>Assignments on this object. Gifts, personal preference and the act of wearing a piece are separate.</summary>
        internal static bool HeldForDuty(Character bot, Item item, bool packing = false, bool ownWear = false) =>
            HeldForDuty(bot, item, packing, ownWear, null);

        private static bool HeldForDuty(Character bot, Item item, bool packing, bool ownWear, AIObjective ownRun) =>
            item.IsSalvageMissionItem || Surgery.Keeps(item) || (Precious.HasHome(item) && item.GetRootInventoryOwner() == bot) || Escort.IsHaul(item, bot) ||
            (!packing && Escort.IsKit(item, bot)) || Teamwork.Delivered(item, bot) || CarryLedger.Blocks(bot, item, GameClock.Now, packing, ownWear, ownRun) ||
            BulkHaul.Claims(item) || Storage.InMovingCrate(item) || Outfit.IsReserved(item, packing || ownWear ? bot : null) ||
            Armory.IsIssued(item) || Armory.Promised(item) || Sidearm.Reserved(item) || Sidearm.LockOf(bot) == item;

        /// <summary>Changing owners also takes the contents. Check every nested duty item before moving the carrier.</summary>
        internal static bool ReservedForDuty(Character bot, Item item, bool ownWear = false) =>
            bot == null || item == null || item.Removed || HeldForDuty(bot, item, ownWear: ownWear) ||
            AIObjectiveHandOver.Committed(bot, item) ||
            item.OwnInventory?.FindItem(i => HeldForDuty(bot, i) || AIObjectiveHandOver.Committed(bot, i), recursive: true) != null;

        /// <summary>For an existing return trip only. A handover's own CanOffer check must not veto itself.</summary>
        internal static bool Reassigned(Character bot, Item item) =>
            Tidy.IsGiven(item, bot) || AIObjectiveHandOver.Committed(bot, item) || Teamwork.Delivered(item, bot) ||
            Escort.IsHaul(item, bot) || Escort.IsKit(item, bot) || BulkHaul.Claims(item) || Surgery.Keeps(item) ||
            Armory.IsIssued(item) || Sidearm.Reserved(item) || Armory.Promised(item) || Outfit.ReservedBy(item) != null;

        /// <summary>Only a kit's own portable claim permits it to go in a bag. Contents cannot hitch a ride.</summary>
        private static bool KeepInPlace(Character bot, Item item) =>
            Protected(bot, item, packing: true) || AIObjectiveHandOver.Committed(bot, item) ||
            item.OwnInventory?.FindItem(i => Protected(bot, i) || AIObjectiveHandOver.Committed(bot, i), recursive: true) != null;

        /// <summary>Count a protected bag in the inventory census but never deposit unrelated cargo into it.</summary>
        internal static List<ItemContainer> PackingBags(Character bot, CharacterInventory inv)
        {
            var bags = Bags(bot, inv);
            bags.RemoveAll(bag =>
            {
                for (var holder = bag.Item; holder != null; holder = holder.Container)
                {
                    if (bot.HeldItems.Contains(holder) || Protected(bot, holder, packing: true) || AIObjectiveHandOver.Committed(bot, holder)) { return true; }
                }
                return false;
            });
            return bags;
        }

        /// <summary>Only ordinary self-packing may use an existing stack. A handover always needs an empty spot.</summary>
        internal static bool SlotAllowed(InvSlotType type, bool occupied, bool emptyOnly, bool sameKind) =>
            type == InvSlotType.Any && (!occupied || (!emptyOnly && sameKind));

        /// <summary>Caller checks the loan or delivery, proximity and sight. Recompute capacity when they meet.</summary>
        internal static bool CanReceive(Character giver, Character receiver, Item item) =>
            ReceivingSlot(giver, receiver, item, out _) != null;

        /// <summary>Use the giver as actor so the receiving inventory records the handover, including inside a bag.</summary>
        internal static bool TryReceive(Character giver, Character receiver, Item item)
        {
            var destination = ReceivingSlot(giver, receiver, item, out int at);
            return destination != null && destination.TryPutItem(item, at, allowSwapping: false, allowCombine: false, user: giver) &&
                !item.Removed && item.ParentInventory == destination && destination.GetItemAt(at) == item &&
                item.GetRootInventoryOwner() == receiver && !receiver.HasEquippedItem(item) && !receiver.HeldItems.Contains(item);
        }

        private static Inventory ReceivingSlot(Character giver, Character receiver, Item item, out int at)
        {
            at = -1;
            if (!Config.Enabled || !Config.IsAuthority || giver == receiver || !Config.IsManagedBot(giver) || !Config.IsManagedBot(receiver) ||
                giver.TeamID != receiver.TeamID || giver.LockHands || receiver.LockHands || giver.IsIncapacitated || receiver.IsIncapacitated ||
                receiver.Inventory is not CharacterInventory inv || inv.Locked || giver.Inventory == null || giver.Inventory.Locked ||
                !Accessible(giver, item) || giver.HasEquippedItem(item) || giver.HeldItems.Contains(item) || !BagCargo(item) ||
                item.IsSalvageMissionItem || item.Illegitimate || item.HiddenInGame || item.NonInteractable || item.OrderedToBeIgnored ||
                ItemBans.Banned(item.Prefab)) { return null; }
            if (item.AllowedSlots.Contains(InvSlotType.Any))
            {
                for (int i = 0; i < inv.Capacity; i++)
                {
                    if (!SlotAllowed(inv.SlotTypes[i], inv.GetItemAt(i) != null, emptyOnly: true, sameKind: false) ||
                        !inv.CanBePutInSlot(item, i)) { continue; }
                    at = i;
                    return inv;
                }
            }
            if (!Settings.Enabled) { return null; }
            return BestBag(PackingBags(receiver, inv), item, out at, emptyOnly: true)?.Inventory;
        }
    }
}
