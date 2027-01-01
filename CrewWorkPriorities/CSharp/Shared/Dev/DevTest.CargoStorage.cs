using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Check cargo stowage without changing a switch, accepting an order or moving any items.</summary>
    internal static partial class DevTest
    {
        private static void CargoStorageSmoke()
        {
            Check("貨架最後一件剛離架、在手或落地都不能報完成", CargoSpace.ClearConfirmed(0, false, 0) &&
                !CargoSpace.ClearConfirmed(1, false, 0) && !CargoSpace.ClearConfirmed(0, true, 0) &&
                !CargoSpace.ClearConfirmed(0, false, 1), "貨架驗收須同時核對架上、在途及中斷物品");
            // A captain can allow just one of the two categories, both or neither. Never change live settings here.
            bool suits = Storage.CargoAllowed(true, false, false, true, false) && !Storage.CargoAllowed(true, false, false, false, true);
            bool boxes = Storage.CargoAllowed(false, true, false, false, true) && !Storage.CargoAllowed(false, true, false, true, false);
            bool ordinary = Storage.CargoAllowed(false, false, false, false, false);
            bool held = !Storage.CargoAllowed(false, false, true, true, true) && !Storage.CargoAllowed(true, false, true, true, true)
                && !Storage.CargoAllowed(false, true, true, true, true);
            Check("貨架收納：兩個開關各自生效，預留時連一般物品都不放", suits && boxes && ordinary && held,
                $"潛水衣 {suits}，砲塔彈藥箱 {boxes}，一般物品 {ordinary}，預留 {held}");

            if (!Config.IsAuthority || Storage.MapVessel == null) { return; }
            Item rack = null, locker = null, crate = null, suit = null, box = null, cargo = null;
            var wrong = new List<string>();
            int tested = 0;
            foreach (var item in ItemScan.World)
            {
                if (item.Removed || item.Submarine != Storage.MapVessel) { continue; }
                if (item.HasTag(Tags.CargoMissionItem)) { cargo ??= item; continue; }
                if (item.HasTag(Tags.HeavyDivingGear)) { suit ??= item; }
                if (AmmoStock.IsBox(item) || item.HasTag("hybammobox".ToIdentifier()))
                {
                    bool portable = item.HasTag("crate".ToIdentifier()) || item.HasTag("smallitem".ToIdentifier());
                    if (Storage.CargoAmmo(item) == portable) { wrong.Add(item.Name); }
                    tested++;
                    if (!portable) { box ??= item; }
                }
                if (item.GetComponent<ItemContainer>()?.Inventory == null) { continue; }
                if (!item.HasTag("cargocontainer".ToIdentifier()))
                {
                    if (item.HasTag("crate".ToIdentifier())) { crate ??= item; }
                    if (item.HasTag("divingsuitcontainer".ToIdentifier()) || item.HasTag("ammoboxcontainer".ToIdentifier())) { locker ??= item; }
                }
                else if (item.ParentInventory == null && item.GetComponent<Pickable>() == null) { rack ??= item; }
            }
            if (tested > 0) { Sweep("貨架收納：砲塔彈藥箱與小物品、貨箱分開辨認", wrong, tested, "件"); }
            Check("貨架收納：貨架、專用櫃和貨箱分開辨認",
                (rack == null || Storage.CargoRack(rack)) && !Storage.CargoRack(locker) && !Storage.CargoRack(crate),
                $"貨架 {rack?.Name}，專用櫃 {locker?.Name}，貨箱 {crate?.Name}");
            if (rack == null) { return; }
            void CheckItem(Item item, bool expected)
            {
                if (item == null) { return; }
                Check("貨架收納：分區和直接放入的判斷一致", Storage.MayStoreOnCargo(rack, item) == expected &&
                    HomeScope.CargoAllows(rack, item) == expected && Storage.MayStoreOnCargo(locker, item) && Storage.MayStoreOnCargo(crate, item),
                    $"{rack.Name}，{item.Name}，應允許 {expected}");
            }
            if (suit != null && !AmmoStock.IsBox(suit)) { CheckItem(suit, !CargoSpace.Reserved && Storage.Settings.SuitsOnCargo); }
            if (box != null && !box.HasTag(Tags.HeavyDivingGear)) { CheckItem(box, !CargoSpace.Reserved && Storage.Settings.AmmoOnCargo); }
            CheckItem(cargo, true);
        }
    }
}
