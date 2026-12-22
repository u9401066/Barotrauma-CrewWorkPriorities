using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What is free to take, and weapons put back afterwards.</summary>
    internal static partial class Armory
    {
        private static readonly List<Item> looseList = new List<Item>();
        private static double looseAt = double.NegativeInfinity;
        private const double LooseListTime = 3.0;

        /// <summary>
        /// The weapons in our cabinets and on our floors, at most a few seconds old; ask <see cref="IsLoose"/> again before
        /// taking one. (2.20.3: every bot without a sidearm went through every item aboard on each of its scans, twice
        /// when the cabinets were locked: four fifths of what CWP took of the server's time with nine bots.)
        /// </summary>
        internal static IReadOnlyList<Item> LooseWeapons(double now)
        {
            if (now - looseAt >= LooseListTime || now < looseAt)
            {
                looseAt = now;
                looseList.Clear();
                foreach (var item in Item.ItemList) { if (IsLoose(item)) { looseList.Add(item); } }
            }
            return looseList;
        }

        private static void ResetLoose()
        {
            looseList.Clear();
            looseAt = double.NegativeInfinity;
        }

        internal static bool IsLoose(Item item)
        {
            if (item.Removed || item.Condition <= 0f || item.Illegitimate || !Weapons.IsWeapon(item)) { return false; }
            var root = item.GetRootInventoryOwner();
            if (root is Character) { return false; }
            if (!WorldState.IsCrewSub(item.Submarine ?? root?.Submarine)) { return false; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.HasTag(DontTakeItems)) { return false; }
            }
            var holdable = item.GetComponent<Holdable>();
            return holdable == null || !holdable.Attached;
        }

        private static bool CanStow(Character bot, Item item)
        {
            var inventory = bot.Inventory;
            if (item.AllowedSlots.Contains(InvSlotType.Any) && inventory.IsAnySlotAvailable(item)) { return true; }
            foreach (var slots in item.AllowedSlots)
            {
                if (slots == InvSlotType.Any || slots.HasFlag(InvSlotType.RightHand) || slots.HasFlag(InvSlotType.LeftHand)) { continue; }
                if (LimbSlots.Where(s => slots.HasFlag(s)).All(s => inventory.GetItemInLimbSlot(s) == null)) { return true; }
            }
            return false;
        }

        /// <summary>Locked cabinets, ID-card restricted containers, non-interactable items.</summary>
        public static bool IsLocked(Item item, Character bot)
        {
            if (!item.IsInteractable(bot)) { return true; }
            for (var parent = item.Container; parent != null; parent = parent.Container)
            {
                if (parent.OwnInventory?.Locked == true || !parent.IsInteractable(bot)) { return true; }
                foreach (var container in parent.GetComponents<ItemContainer>())
                {
                    if (!container.HasRequiredItems(bot, addMessage: false)) { return true; }
                }
            }
            return false;
        }

        // ---------- returning ----------

        /// <summary>
        /// Issued weapons go back once the boarding is over: to their home by the storage plan (<see cref="Storage.HomeFor"/>,
        /// 2.20.7: the cabinet the rest of their kind goes to), else the cabinet they came from; the one that became the bot's
        /// sidearm stays. With nowhere to go it stays on the bot, for tidying to put away later.
        /// </summary>
        private static void ReturnWeapons(double now)
        {
            foreach (var pair in issued.ToList())
            {
                var weapon = pair.Key;
                var record = pair.Value;
                var bot = record.Bot;
                if (cause == DrawCause.Order && CombatRoles.OrderedToFight(bot)) { continue; }
                if (weapon.Removed || bot.Removed || bot.IsDead)
                {
                    issued.Remove(weapon);
                    continue;
                }
                if (weapon.GetRootInventoryOwner() != bot)
                {
                    issued.Remove(weapon);
                    if (record.Objective != null && weapon.Container != null)
                    {
                        lastReturn = now;
                        Log.Line($"[CWP] {bot.Name} 已歸還 {weapon.Name} 到 {weapon.Container.Name} @ {Storage.HullName(weapon.Container.CurrentHull)}", Color.LightGreen);
                        Speech.Say(bot, Talk.Chatter, Topic.Armory, Lines.Get("combat.arm.return", "[item]放回[where]了。", ("item", weapon.Name), ("where", weapon.Container.Name)), "cwparmreturn", 120f);
                    }
                    continue;
                }
                var manager = ManagerOf(bot);
                if (manager == null) { continue; }
                if (record.Objective != null)
                {
                    if (manager.Objectives.Contains(record.Objective)) { continue; }
                    record.Objective = null;
                    if (++record.Attempts >= MaxReturnAttempts)
                    {
                        issued.Remove(weapon);
                        Log.Line($"[CWP] {bot.Name} 無法把 {weapon.Name} 放回 {record.Target?.Item?.Name ?? "櫃子"}，留在身上（之後收納再收）", Color.Orange);
                        continue;
                    }
                    record.NextTry = now + ReturnRetry;
                }
                if (now < record.NextTry || !WorldState.IsAvailable(bot) || Escort.HasActiveOrders(manager)) { continue; }
                // Its only (or best) weapon: kept as the sidearm instead of going back to the cabinet.
                if (Sidearm.Keeps(bot, weapon))
                {
                    issued.Remove(weapon);
                    Log.Line($"[CWP] {bot.Name} 把配發的 {weapon.Name} 留著當常備武器（不放回 {record.Origin?.Item?.Name ?? "櫃子"}）", Color.LightGreen);
                    continue;
                }
                if (Executor.Trips.Active(manager, out _) != null) { continue; }
                // Its home by the storage plan (the ownership boundary is inside it), else where it came from if that is still
                // of its own place, has room and opens for it (a crewmate with the key may have brought it).
                var target = Storage.HomeFor(weapon, bot);
                var origin = record.Origin;
                if (target == null && origin?.Item != null && !origin.Item.Removed && origin.Item.HasAccess(bot) && HomeScope.MayStore(weapon, origin.Item) && origin.Inventory.CanBePut(weapon)) { target = origin; }
                if (target == null)
                {
                    issued.Remove(weapon);
                    Log.Line($"[CWP] {bot.Name} 沒有櫃子放得下配發的 {weapon.Name}（{Storage.HomeReason(weapon)}）→ 先留在身上，之後收納再收", Color.Orange);
                    continue;
                }
                var objective = new AIObjectiveContainItem(bot, weapon, target, manager)
                {
                    RemoveEmpty = false,
                    AllowToFindDivingGear = false
                };
                Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Return, $"{weapon.Name}→{target.Item.Name}", Settings.ReturnPriority, Cond.NotBoarded));
                record.Objective = objective;
                record.Target = target;
            }
        }
    }
}
