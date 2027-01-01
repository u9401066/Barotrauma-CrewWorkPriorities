using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Supply checks shared by loadout planning, the fetch and the last check at the gear.</summary>
    internal static partial class Loadout
    {
        /// <summary>Vanilla sockets accept both gases. The wrong gas explodes when the tool is used.</summary>
        internal static bool WrongTank(Item tool, Item item)
        {
            if (tool == null || item == null) { return false; }
            if (DivingGear.IsDivingGear(tool)) { return item.HasTag(Tags.WeldingFuel); }
            if (tool.GetComponent<RepairTool>() is not RepairTool repair) { return false; }
            return repair.StructureFixAmount > 0f && item.HasTag(Tags.OxygenSource) ||
                repair.StructureFixAmount < 0f && item.HasTag(Tags.WeldingFuel);
        }

        internal static bool UnsafeLoad(Item tool) => tool?.OwnInventory != null &&
            (tool.GetComponent<RepairTool>() != null || DivingGear.IsDivingGear(tool)) && tool.OwnInventory.AllItems.Any(item => WrongTank(tool, item));

        /// <summary>Restrict a broad profile to the tool's declared inputs even if a cargo pocket also takes batteries.</summary>
        private static bool ToolInput(Item tool, ItemPrefab supply)
        {
            if (tool.GetComponent<RepairTool>() is not RepairTool repair) { return true; }
            if ((repair.StructureFixAmount > 0f && supply.Tags.Contains(Tags.OxygenSource)) ||
                (repair.StructureFixAmount < 0f && supply.Tags.Contains(Tags.WeldingFuel))) { return false; }
            var inputs = ItemCatalog.Of(tool.Prefab)?.ToolInputs;
            return inputs == null || inputs.Length == 0 || inputs.Any(id => id == supply.Identifier || supply.Tags.Contains(id));
        }

        internal static float FillFloor(GearEntry entry) => Math.Max(entry.FillMin + 1f, 50f);

        /// <summary>Judge the actual unit. A broad tag in the profile cannot override socket restrictions or gas safety.</summary>
        internal static bool FitsFill(Item item, ItemContainer target, GearEntry entry, float minimum) =>
            item != null && !item.Removed && target?.Inventory != null && item.Container != target.Item &&
            item.ConditionPercentage >= minimum && (entry == null ? item.HasTag(Tags.OxygenSource) : entry.IsFill(item)) &&
            !WrongTank(target.Item, item) && ToolInput(target.Item, item.Prefab) && target.CanBeContained(item) && target.ShouldBeContained(item, out _) &&
            (entry != null || DivingGear.OxygenSlot(target) is not int index || target.CanBeContained(item, index));

        /// <summary>Do not count an installed unit, another job's supplies or a protected cabinet as reserve stock.</summary>
        private static bool FreeSupply(Item item) =>
            !ItemBans.Banned(item.Prefab) && !HomeScope.NotOurs(item) && Storage.MayTakeFrom(item.Container) &&
            !DivingGear.IsDivingGear(item.Container) && item.Container?.GetComponent<RepairTool>() == null &&
            !Item.DeconstructItems.Contains(item) && !Storage.InSalePile(item) && !SupplySource.Claimed(item, out _) &&
            TakeGate.Judge(item) == PlayerFirstVerdict.Free;

        /// <summary>Inside the bot's own inventory only accessible pockets count, never a suit, cutter or powered device.</summary>
        internal static bool CanDrawSupply(Item item, Character bot)
        {
            if (item == null || item.Removed || Outfit.IsReserved(item, bot) || Armory.IsLocked(item, bot) || !item.HasAccess(bot)) { return false; }
            if (item.GetRootInventoryOwner() == bot)
            {
                return !HomeScope.NotOurs(item) && !ItemBans.Banned(item.Prefab) && !BulkHaul.Claims(item) && !Surgery.Keeps(item) &&
                    !Storage.IsSled(item.Container) && Pockets.Accessible(bot, item);
            }
            return FreeSupply(item);
        }

        /// <summary>The owner may use a pocket spare while away. A refill fetched from stock must pass the home gate.</summary>
        internal static bool RefillSource(Character bot, Item item) =>
            (item.GetRootInventoryOwner() == bot || IsRestockSource(item, bot)) && CanDrawSupply(item, bot);

        internal static bool CanFetchFill(Character bot, Item item, ItemContainer target, GearEntry entry, float minimum) =>
            FitsFill(item, target, entry, minimum) && RefillSource(bot, item);

        /// <summary>Use the fullest compatible spare in reach. Vanilla's containment objective would take the first match.</summary>
        internal static Item CarriedFill(Character bot, ItemContainer target, GearEntry entry, float minimum)
        {
            if (bot?.Inventory == null) { return null; }
            Item best = null;
            foreach (var item in bot.Inventory.FindAllItems(i => FitsFill(i, target, entry, minimum), recursive: true))
            {
                if ((best == null || item.ConditionPercentage > best.ConditionPercentage) && CanDrawSupply(item, bot)) { best = item; }
            }
            return best;
        }

        private static bool CarriesFill(Character bot, GearEntry entry, ItemContainer container) =>
            CarriedFill(bot, container, entry, FillFloor(entry)) != null;

        /// <summary>Missing fuel for one model must not prevent a refill of a different model in the same profile.</summary>
        private static bool FindFill(Character bot, GearEntry entry, double now, out Item tool, out ItemContainer container)
        {
            foreach (var held in bot.Inventory.FindAllItems(entry.Matches, recursive: true))
            {
                if (!NeedsFill(entry, held, out var slot) || HealthScanner.WaitsForBattery(bot, held) ||
                    !held.HasAccess(bot) || Armory.IsLocked(held, bot) || BulkHaul.Claims(held) || Surgery.Keeps(held)) { continue; }
                if (!CarriesFill(bot, entry, slot) && !Aboard(entry, true, now, bot, slot)) { continue; }
                tool = held;
                container = slot;
                return true;
            }
            tool = null;
            container = null;
            return false;
        }
    }
}
