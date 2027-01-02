using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Deterministic checks for travel, handovers and interruption. No spawned items or mutable world state.</summary>
    internal static partial class DevTest
    {
        private static void PocketDutyChecks()
        {
            Check("口袋：轉交只用空格，不可換手或疊入已有物品，自己收納仍可疊同類",
                Pockets.SlotAllowed(InvSlotType.Any, false, true, false) &&
                !Pockets.SlotAllowed(InvSlotType.LeftHand, false, true, false) &&
                !Pockets.SlotAllowed(InvSlotType.RightHand, false, true, false) &&
                !Pockets.SlotAllowed(InvSlotType.Any, true, true, true) &&
                !Pockets.SlotAllowed(InvSlotType.Any, true, false, false) &&
                Pockets.SlotAllowed(InvSlotType.Any, true, false, true));

            bool active = true;
            var delivery = new CarryLedger.CarryClaim { Holds = () => active, Grace = 3.0 };
            var entry = new CarryLedger.Entry();
            entry.Claims.Add(delivery);
            entry.Claims.Add(new CarryLedger.CarryClaim { MayPack = true });
            Check("口袋：同時有護衛自用和交付任務，交付優先，不準收袋或借出",
                entry.Blocks(0, true, false) && entry.Blocks(0, false, false));
            active = false;
            bool grace = entry.Blocks(1, true, false) && entry.Blocks(3.99, true, false);
            active = true;
            bool resumed = entry.Blocks(4, true, false) && entry.Blocks(90, true, false);
            active = false;
            Check("口袋：打斷後仍保留，續接重計緩衝；交付結束才能收袋，護衛自用仍不可外借",
                grace && resumed && entry.Blocks(91, true, false) && !entry.Blocks(94, true, false) &&
                entry.Blocks(94, false, false));

            entry.Claims.Clear();
            entry.Claims.Add(new CarryLedger.CarryClaim { OwnWear = true, MayPack = true });
            bool own = !entry.Blocks(0, false, true) && entry.Blocks(0, false, false);
            entry.Claims.Add(new CarryLedger.CarryClaim { Until = 300 });
            Check("口袋：本人可穿戴預留件，其他交接到期前不能豁免，時限到才放行",
                own && entry.Blocks(299.99, false, true) && !entry.Blocks(300, false, true));

            entry.Claims.Clear();
            var maker = new object();
            var other = new object();
            entry.Claims.Add(new CarryLedger.CarryClaim { Owner = "CWP", TaskIdentity = maker });
            Check("原料：原任務可用自己的取料，另一件同名任務或普通交付不可使用",
                !entry.Blocks(30, false, false, maker) && entry.Blocks(30, false, false, other) &&
                entry.Blocks(30, false, false));
            entry.Claims.Add(new CarryLedger.CarryClaim { Owner = "CWP", TaskIdentity = other, Until = 45 });
            Check("原料：同件有另一任務保留，任何一方都不能單獨解鎖，另一方到期才可用",
                entry.Blocks(30, false, false, maker) && entry.Blocks(30, false, false, other) &&
                !entry.Blocks(45, false, false, maker));
            entry.Claims.Add(new CarryLedger.CarryClaim { Owner = "交接" });
            Check("原料：無任務識別的交付保留不可被原製作任務略過",
                entry.Blocks(46, false, false, maker) && entry.Blocks(46, false, false, null));

            entry.Claims.Clear();
            var armourTrip = new object();
            entry.Claims.Add(new CarryLedger.CarryClaim { TaskIdentity = armourTrip, Until = 180 });
            entry.Claims.Add(new CarryLedger.CarryClaim { Until = 100 });
            entry.CompletePickup(null);
            bool stillAssigned = entry.Blocks(105, false, false);
            entry.CompletePickup(armourTrip);
            Check("戰備：穿妥後由戰備紀錄接手，仍須等獨立交接結束，無須再等領取寬限",
                stillAssigned && entry.Blocks(90, false, false) && !entry.Blocks(105, false, false));

            Check("整理：騰位只還滿背包的主格，裝袋、已騰空或已改手持就取消，平時仍可還袋內物資",
                Tidy.ReturnSlot(true, true, false, InvSlotType.Any) && !Tidy.ReturnSlot(true, false, false, InvSlotType.Any) &&
                !Tidy.ReturnSlot(true, true, true, InvSlotType.Any) && !Tidy.ReturnSlot(false, true, false, InvSlotType.RightHand) &&
                Tidy.ReturnSlot(false, false, true, InvSlotType.Any));
        }
    }
}
