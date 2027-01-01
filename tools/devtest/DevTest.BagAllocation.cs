using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Bag triage, real free space, and protected stock. This check never asks for or moves anything.</summary>
    internal static partial class DevTest
    {
        internal static void BagAllocationChecks()
        {
            int first = Outfit.BagNeed(empty: true, task: false, crowded: false);
            int departure = Outfit.BagNeed(empty: true, task: true, crowded: false);
            int full = Outfit.BagNeed(empty: true, task: false, crowded: true);
            Check("背包：首次領用優先於換大包", first > Outfit.BagNeed(empty: false, task: true, crowded: true));
            Check("背包：同樣缺包時，出勤準備和空間不足都比平時優先", departure > first && full > first);

            var bare = ManagedBots().FirstOrDefault(c => c.Inventory is CharacterInventory inv && inv.GetItemInLimbSlot(InvSlotType.Bag) == null);
            var ore = Outfit.Ore;
            foreach (var bag in ItemScan.World)
            {
                if (bag.Removed || !bag.AllowedSlots.Contains(InvSlotType.Bag) || Outfit.SlotOf(bag) != InvSlotType.Bag) { continue; }
                if (bare != null)
                {
                    if (bag.GetRootInventoryOwner() is Character || bag.IsSalvageMissionItem || Storage.PlayerPlaced(bag) || TakeGate.IsKept(bag))
                    {
                        Check($"背包：不請求私人物品、已穿戴或任務包 #{bag.ID}", !Outfit.CanOfferBag(bare, bag));
                    }
                    if (Outfit.HasContents(bag) && bag.OwnInventory != null && !Outfit.BagConsent.Allowed(bare, bag))
                    {
                        var offer = new Outfit.BagConsent.Offer(bare, bag);
                        Check($"背包：同一份請示只能回覆一次 #{bag.ID}", offer.Spend() && !offer.Spend());
                        Check($"背包：未獲同意不能在櫃前取走預裝包 #{bag.ID}", !Outfit.MayWearBag(bare, bag, null, packed: true));
                    }
                }
                int free = 0;
                foreach (var container in bag.GetComponents<ItemContainer>())
                {
                    if (container.Inventory == null) { continue; }
                    foreach (var item in container.Inventory.AllItems)
                    {
                        if (item.OwnInventory == null) { continue; }
                        Check($"背包：換包時不把原物放入同包的小包 #{item.ID}", !Outfit.SeparatePocket(item, bag, null));
                    }
                    for (int i = 0; i < container.Inventory.Capacity; i++)
                    {
                        if (container.Inventory.GetItemAt(i) == null) { free++; }
                    }
                }
                if (ore != null && Outfit.HasContents(bag))
                {
                    Check($"背包：可放礦物的空格不超過真正空格 #{bag.ID}", Outfit.Room(bag, ore) <= free);
                }
            }
        }
    }
}
