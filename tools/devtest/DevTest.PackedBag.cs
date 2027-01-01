using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Server-only scenario for the final step at a locker. Never change the equipment of a live crew.</summary>
    internal static partial class DevTest
    {
        private static void PackedBagScenario()
        {
            if (!EmptyProductionRound() || !Prefab("toolbelt", out var belt) || !Prefab("antibleeding1", out var dressing)) { return; }
            var bot = ManagedBots().FirstOrDefault(c => c.Inventory is CharacterInventory inv && c.AIController is HumanAIController &&
                !c.IsIncapacitated && !c.LockHands && inv.GetItemInLimbSlot(InvSlotType.Bag) == null);
            if (bot == null) { Log("情境 packed：略過，沒有空背包欄的船員"); return; }
            Entity.Spawner.AddItemToSpawnQueue(belt, bot.WorldPosition, onSpawned: bag =>
            {
                if (!EmptyProductionRound()) { return; }
                Entity.Spawner.AddItemToSpawnQueue(dressing, bot.WorldPosition, onSpawned: item =>
                {
                    if (!EmptyProductionRound()) { return; }
                    var locker = OpenCabinet(x => x.OwnInventory.CanBePut(bag));
                    if (locker == null || !locker.OwnInventory.TryPutItem(bag, bot) || !bag.OwnInventory.TryPutItem(item, bot))
                    {
                        Log("情境 packed：無法放入測試物資");
                        return;
                    }
                    bot.TeleportTo(locker.WorldPosition);
                    var q = new Outfit.BagConsent.Offer(bot, bag);
                    bool before = Outfit.MayWearBag(bot, bag, null, true);
                    bool approved = Outfit.BagConsent.Resolve(q, 1);
                    var trip = new AIObjectiveChangeClothes(bot, ((HumanAIController)bot.AIController).ObjectiveManager, bag, InvSlotType.Bag);
                    trip.Act(0.1f);
                    bool after = bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == bag && item.Container == bag && item.GetRootInventoryOwner() == bot;
                    bool spent = Outfit.ReservedBy(bag) == null && !Outfit.BagConsent.Allowed(bot, bag) && !Outfit.BagConsent.Resolve(q, 1);
                    Log($"情境 packed：抵櫃前未獲准={!before} 同意={approved} 穿上含物資的包={after} 只使用一次={spent} 伸手可及={bot.CanInteractWith(locker, checkLinked: false)}");
                    Check("背包：同意後確實穿上，保留內容，授權只用一次", !before && approved && after && spent);
                });
            });
        }
    }
}
