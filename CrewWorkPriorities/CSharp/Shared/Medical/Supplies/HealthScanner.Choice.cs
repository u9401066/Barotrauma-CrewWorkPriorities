using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Carrying out the plan: one trip at a time from the restock pass, for caregivers on their own sub.</summary>
    internal static partial class HealthScanner
    {
        /// <summary>
        /// From Loadout's restock pass, after what the profile asks for (its own scanner entries come first): one trip for
        /// the caregiver's scanner or helmet at <see cref="Settings.Priority"/>, when nothing it ranks higher is going on.
        /// </summary>
        internal static bool TryStart(AIObjectiveManager manager, Character c, float above, double now)
        {
            if (!Settings.Enabled || !Config.Enabled || Settings.Priority <= above || c == null || !c.IsBot || !WorldState.IsCaregiver(c)) { return false; }
            if (nextScan.TryGetValue(c, out double next) && now < next) { return false; }
            nextScan[c] = now + ScanInterval;
            // At home (our station while it is home too): the scanner is the sub's, fetched by name across the dock.
            if (c.Inventory is not CharacterInventory inv || c.CurrentHull == null || !HomeScope.IsHome(c.Submarine)) { return false; }
            // 2.21: the common part through the roster (2.22.9 D1: the roster's verdict alone; the 2.20.7 expression is gone).
            if (!RosterSweep.Free(c, new FreeNeed(WorkKind.Errand, WorkClass.Support, Settings.Priority, null, FreeFlags.MainSub | FreeFlags.AllowOrdered, FreeClaims.None), "HealthScanner.TryStart")) { return false; }
            var head = inv.GetItemInLimbSlot(InvSlotType.Head);
            bool usable = Usable(c);
            var carried = Carried(c);
            var scanners = Item.ItemList.Where(i => IsScanner(i) && Free(i, c)).ToList();
            var helmet = HelmetNeeded(c) && Settings.Helmet ? BestHelmet(c, head) : null;
            // The head counts as free only when empty: a hat or a helmet on it stays (Outfit and the profile handle those).
            bool headFree = head == null;
            var plan = Decide(HelmetNeeded(c), usable, carried != null && !usable, head != null && HeadWorn(head) && c.HasEquippedItem(head),
                headFree, scanners.Any(HeadWorn), scanners.Any(i => !HeadWorn(i)), helmet != null, Settings.Helmet);
            switch (plan)
            {
                case Plan.WearHead:
                    return Fetch(manager, c, Nearest(scanners.Where(HeadWorn), c), wear: true, now, plan);
                case Plan.CarryHandheld:
                    return HasRoom(inv) && Fetch(manager, c, Nearest(scanners.Where(i => !HeadWorn(i)), c), wear: false, now, plan);
                case Plan.CarryHeadWorn:
                    return HasRoom(inv) && Fetch(manager, c, Nearest(scanners.Where(HeadWorn), c), wear: false, now, plan);
                case Plan.WearHelmet:
                    // The head-worn scanner into the bag first (it still counts there), then the helmet on.
                    if (head != null && HeadWorn(head))
                    {
                        if (!HasRoom(inv) || !inv.TryPutItem(head, c, new List<InvSlotType> { InvSlotType.Any })) { nextScan[c] = now + FailWait; return false; }
                        Log.Detail(LogArea.Medical, $"[CWP 掃描器] {c.Name}：要戴頭盔（{Why(c)}）→ {head.Name} 收進背包，照樣看得到", Color.LightBlue);
                    }
                    else if (!headFree) { return false; }
                    helmets++;
                    return Fetch(manager, c, helmet, wear: true, now, plan);
            }
            return false;
        }

        private static bool HasRoom(CharacterInventory inv) => Enumerable.Range(0, inv.Capacity).Any(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null);

        /// <summary>
        /// Ours to take: aboard our sub, not in anyone's hands or on anyone, not locked, not cargo, and one we can interact with.
        /// 2.22.10.2 K1: the one supply rule for an ordinary delivery into <paramref name="c"/>'s hands (SupplySource.Judge with
        /// SupplyAsk.Delivery: the sub's own; also not next to a source of harm, not in a machine's output, not claimed by an errand).
        /// </summary>
        private static bool Free(Item i, Character c) =>
            !i.Removed && SupplySource.Judge(i, SupplyAsk.Delivery(c, DrawNeed.Normal)) == SupplyMiss.None && i.IsInteractable(c);

        /// <summary>
        /// The one to take: a charged one before an empty one (2.21.1: the medic took the nearest, often one with no cell, and
        /// then waited for a cell; the empty one stays for the spares' upkeep), then a fuller cell, then the nearest.
        /// </summary>
        private static Item Nearest(IEnumerable<Item> items, Character c) =>
            items.OrderBy(i => Charged(i) ? 0 : 1).ThenBy(i => NeedsCell(i, out _) ? 1 : 0)
                .ThenBy(i => Vector2.DistanceSquared(i.WorldPosition, c.WorldPosition)).FirstOrDefault();

        /// <summary>The best head protection aboard that is ours and free, better than what is on the head now (none: null).</summary>
        private static Item BestHelmet(Character c, Item head)
        {
            float now = head == null || IsScanner(head) ? 0f : Outfit.HeadProtection(head);
            return Item.ItemList.Where(i => !IsScanner(i) && !DivingGear.IsDivingGear(i) && i.GetComponent<Wearable>() is Wearable w && w.AllowedSlots.Contains(InvSlotType.Head) && Free(i, c))
                .Select(i => (Item: i, Score: Outfit.HeadProtection(i))).Where(p => p.Score >= HelmetMin && p.Score > now + 1f)
                .OrderByDescending(p => p.Score).ThenBy(p => Vector2.DistanceSquared(p.Item.WorldPosition, c.WorldPosition)).Select(p => p.Item).FirstOrDefault();
        }

        private static string Why(Character c) => c.CurrentHull == null ? "在船外" : WorldState.Boarded ? "有入侵者" : WorldState.InCombat ? "戰鬥中" : "平時";

        private static bool Fetch(AIObjectiveManager manager, Character c, Item target, bool wear, double now, Plan plan)
        {
            if (target == null) { nextScan[c] = now + FailWait; return false; }
            // The same item again so soon: the last trip didn't get it (unreachable, taken): wait instead of walking in circles.
            if (tried.TryGetValue(c, out var last) && last.Item == target && now - last.At < FailWait) { return false; }
            tried[c] = (target, now);
            var objective = new AIObjectiveGetItem(c, target, manager, equip: wear)
            {
                AllowStealing = false,
                SpeakIfFails = false,
                AllowToFindDivingGear = false,
            };
            if (wear)
            {
                objective.Wear = true;
                objective.EquipSlotType = InvSlotType.Head;
            }
            Executor.Trips.Add(manager, objective, new TripInfo(wear ? GearKind.Wear : GearKind.Carry, $"{PlanName(plan)}({target.Name})", Settings.Priority, Cond.None));
            fetched++;
            string battery = NeedsBattery(target) ? $"，電池 {(Battery(target)?.ConditionPercentage ?? 0f):0}%" : "";
            Log.Line($"[CWP 掃描器] {c.Name}：{PlanName(plan)} → 去拿 {target.Name}（{(HelmetNeeded(c) ? $"要戴頭盔：{Why(c)}" : "不用戴頭盔")}{battery}；優先度 {Settings.Priority:0}，排在驗血型、抽血之後）", Color.LightBlue);
            return true;
        }
    }
}
