using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class DevTest
    {
        // Exercise the live table synchronously in a private round. Touch no inventory and leave no test claims behind.
        private static void SupplyClaimPressure()
        {
            var bot = Roster.Bots.FirstOrDefault(c => c != null && !c.Removed && !c.IsDead && c.Inventory != null);
            var free = ItemScan.World.Where(i => i != null && !i.Removed && !(i.GetRootInventoryOwner() is Character)
                && !SupplySource.Claimed(i, out _));
            var part = bot == null ? null : free.FirstOrDefault(i => i.ParentInventory != null && Fabrication.Usable(i, bot));
            if (part == null) { Check("預留壓力：需要一件船員可取用的公用材料", false); return; }
            var items = new[] { part }.Concat(free.Where(i => i != part).Take(160)).ToArray();
            if (items.Length < 161) { Check("預留壓力：需至少 161 件空閒實物", false); return; }
            var owner = new WorkKey(WorkKind.Help, part.ID);
            var other = new WorkKey(WorkKind.Job, items[1].ID);
            Check("預留競用：已派出的製造取料遇到新的跑腿預留時讓出材料",
                Fabrication.YieldsToDelivery(bot, part, owner), $"{part.Prefab.Identifier} #{part.ID}");
            try
            {
                bool accepted = items.All(i => SupplySource.Claim(i, owner));
                int retained = items.Count(i => SupplySource.Claimed(i, out var key) && key.Equals(owner));
                bool exclusive = !SupplySource.Claim(items[0], other);
                bool protectedPart = !Fabrication.Usable(part, bot) && SupplySource.Claimed(part, out var by) && by.Equals(owner);
                SupplySource.Unclaim(items[0], owner);
                Check("求援預留：製造等跑腿釋放後才可取用同一件材料",
                    protectedPart && Fabrication.Usable(part, bot), $"{part.Prefab.Identifier} #{part.ID}");
                bool released = SupplySource.Claim(items[0], other);
                Check("預留壓力：前 161 件仍屬原任務，解除後才可改派",
                    accepted && retained == items.Length && exclusive && released, $"保留 {retained}，互斥 {exclusive}，釋放 {released}");
            }
            finally
            {
                foreach (var item in items) { SupplySource.Unclaim(item, owner); }
                SupplySource.Unclaim(items[0], other);
            }
        }
    }
}
