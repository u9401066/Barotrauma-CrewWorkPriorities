using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Different kinds of teamwork share one board source. Check their owners, and any crates in transit.</summary>
    internal static partial class DevTest
    {
        internal static void LogisticsCareChecks()
        {
            var care = Teamwork.HelpGoal(Teamwork.Kind.PlayerCare, 201, 11, 32);
            var ammo = Teamwork.HelpGoal(Teamwork.Kind.AmmoShare, 202, 11, 0);
            var repair = Teamwork.HelpGoal(Teamwork.Kind.TakeOver, 203, 11, 0);
            var clear = Teamwork.HelpGoal(Teamwork.Kind.ClearPath, 204, 11, 0);
            Check("協作目標：送藥跟著傷患，送彈匣跟著收件人，不以物品或下令人代替傷患",
                care.Kind == GoalKind.Care && care.Target == 32 && ammo.Kind == GoalKind.Supply && ammo.Target == 11 &&
                Teamwork.HelpGoal(Teamwork.Kind.PlayerCare, 201, 11, 0).Kind == GoalKind.None);
            Check("協作目標：接手修理與清路各自跟著設備與障礙物",
                repair.Kind == GoalKind.Repair && repair.Target == 203 && clear.Kind == GoalKind.Cleanup && clear.Target == 204);

            var first = new WorkKey(WorkKind.Deliver, 24, (int)HomeTask.Deliver);
            var last = new WorkKey(WorkKind.Deliver, 31, (int)HomeTask.Deliver);
            var fab = new WorkKey(WorkKind.Deliver, 32, (int)HomeTask.FabHelp);
            var a = PlayerRequests.DeliveryGoal(first, 3, HomeTask.Deliver);
            var b = PlayerRequests.DeliveryGoal(last, 3, HomeTask.Deliver);
            var c = PlayerRequests.DeliveryGoal(fab, 4, HomeTask.FabHelp);
            Check("補給目標：同一請求首尾兩趟同組，下一張製造補料另組",
                a.Kind == GoalKind.Request && a.Target == 3 && b.Kind == a.Kind && b.Target == a.Target &&
                c.Kind == GoalKind.Request && c.Target == 4);
            Check("補給目標：不同請求、錯誤任務或補庫單不能歸入送貨",
                PlayerRequests.DeliveryGoal(first, 4, HomeTask.Deliver).Kind == GoalKind.None &&
                PlayerRequests.DeliveryGoal(first, 3, HomeTask.FabHelp).Kind == GoalKind.None &&
                PlayerRequests.DeliveryGoal(new WorkKey(WorkKind.Restock, 24, (int)HomeTask.Deliver), 3, HomeTask.Deliver).Kind == GoalKind.None);

            // Compare a held crate with both independent views while it is being carried, including after a lease ends.
            foreach (var bot in Character.CharacterList)
            {
                if (bot.Removed || bot.IsDead || !bot.IsBot || bot.Inventory is not CharacterInventory || !Config.IsManagedBot(bot)) { continue; }
                foreach (var crate in bot.HeldItems.Distinct())
                {
                    if (!Storage.IsCrate(crate) || crate.GetComponent<ItemContainer>() is not ItemContainer cargo ||
                        cargo.Inventory == null || !cargo.DrawInventory || !cargo.AllowAccess || cargo.AutoInject) { continue; }
                    Check($"搬運：手持箱 #{crate.ID} 不再是收納家具或另一次搬運的取貨點",
                        Storage.InTransit(crate) && !Storage.MapCabinets().Contains(crate) && !Storage.CabinetInfo(crate, out _, out _, out _));
                    var units = CarryLedger.Units(bot);
                    var kept = new Dictionary<Item, string>();
                    var missing = new List<Item>();
                    foreach (var item in cargo.Inventory.AllItems)
                    {
                        if (!units.Any(u => u.In == cargo.Inventory && u.In.GetItemsAt(u.Slot).Contains(item)) ||
                            !Storage.InMovingCrate(item) || Storage.MayOffer(item, GameClock.Now, out _, put: false) ||
                            CarryLedger.KeptBy(bot, item, kept, GameClock.Now, out _) == null) { missing.Add(item); }
                    }
                    if (cargo.Inventory.AllItems.Any())
                    {
                        Check($"搬運：箱 #{crate.ID} 內容物可點收但不拆開另派", missing.Count == 0,
                            string.Join("、", missing.Take(3).Select(i => $"{i.Name}#{i.ID}")));
                    }
                }
            }
        }
    }
}
