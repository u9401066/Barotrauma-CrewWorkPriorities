using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The hands and the worn slots. Vanilla moves what is in the hands into a backpack slot when the bot takes something
    /// into them, and keeps a list of those things to put back into the hands later (AIController.unequippedItems). Only a
    /// cleanup or taking a suit off empties that list, so they sat in the slots for good (tidying and the pockets leave them
    /// alone while listed) and came back into the hands at the next suit change: here one that has been listed a minute
    /// (&lt;Carry unequipped&gt;) while nothing is fetching something into the hands is taken off it (clothes that came off
    /// for a suit stay listed). And when an equip finds the hands or the slot taken by something that can't go to a free
    /// backpack slot (full slots, mod clothes without a backpack slot), vanilla drops it or gives the equip up: here it is
    /// put into a bag first, or a loose thing from the slots goes into a bag to make room (&lt;Carry free&gt;).
    /// </summary>
    internal static partial class CarryLedger
    {
        private const double TickInterval = 5.0;
        private const double FreeLogHold = 60.0;
        private const double PruneInterval = 300.0;
        private static double nextPrune;
        private static readonly Dictionary<Character, double> nextTick = new Dictionary<Character, double>();
        private static readonly Dictionary<Item, double> unequippedSince = new Dictionary<Item, double>();
        private static readonly Dictionary<(Character, ItemPrefab), double> freeLogged = new Dictionary<(Character, ItemPrefab), double>();
        private static int trimmed, freed;
        /// <summary>Items whose letting go was logged (once each a round).</summary>
        private static readonly HashSet<Item> trimLogged = new HashSet<Item>();

        private static void ResetEquip()
        {
            trimLogged.Clear();
            nextPrune = 0;
            nextTick.Clear();
            unequippedSince.Clear();
            freeLogged.Clear();
            trimmed = freed = 0;
        }

        /// <summary>Per bot, from the objective sort (every few seconds): vanilla's re-equip list, and the 10-minute line.</summary>
        internal static void Tick(AIObjectiveManager manager, Character bot)
        {
            if (!Config.Enabled || !Config.IsAuthority || bot == null || !Config.IsManagedBot(bot) || bot.AIController is not HumanAIController ai) { return; }
            double now = Timing.TotalTime;
            if (nextTick.TryGetValue(bot, out double due) && now < due) { return; }
            if (nextTick.Count > 256) { nextTick.Clear(); }
            nextTick[bot] = now + TickInterval;
            // Entries of used-up or gone items (a bandage applied, a bot dead) are dropped now and then.
            if (now >= nextPrune)
            {
                nextPrune = now + PruneInterval;
                Prune();
            }
            Trim(bot, ai, manager, now);
            SummaryLine(bot, now);
        }

        /// <summary>
        /// Takes off vanilla's re-equip list what has been on it &lt;Carry unequipped&gt; seconds while nothing fetches
        /// something into the hands (a GetItem with equip running). Not clothes: what came off for a suit goes back on.
        /// </summary>
        private static void Trim(Character bot, HumanAIController ai, AIObjectiveManager manager, double now)
        {
            var list = ai.unequippedItems;
            if (Settings.Unequipped <= 0f || list.Count == 0) { return; }
            bool equipping = manager.Objectives.Concat(manager.CurrentOrders.Where(o => o?.Objective != null).Select(o => o.Objective))
                .Any(o => o.GetSubObjectivesRecursive(includingSelf: true).Any(s => s is AIObjectiveGetItem { Equip: true }));
            foreach (var item in list.ToList())
            {
                if (item == null || item.Removed) { continue; }
                if (!unequippedSince.TryGetValue(item, out double since))
                {
                    if (unequippedSince.Count > 1024) { unequippedSince.Clear(); }
                    unequippedSince[item] = now;
                    continue;
                }
                if (now - since < Settings.Unequipped || equipping || item.GetComponent<Wearable>() != null) { continue; }
                list.Remove(item);
                unequippedSince.Remove(item);
                trimmed++;
                if (!trimLogged.Contains(item) && trimLogged.Add(item)) { Log($"{bot.Name}：{item.Name} 不再等著拿回手上（{now - since:0} 秒前被原版換下來，現在沒有要拿東西在手上的工作）→ 交給口袋和收納", Color.LightBlue); }
            }
            // Gone from the list some other way (re-equipped, a cleanup): forget when it was seen.
            if (unequippedSince.Count > 64)
            {
                foreach (var gone in unequippedSince.Keys.Where(i => i.Removed || !list.Contains(i)).ToList()) { unequippedSince.Remove(gone); }
            }
        }

        /// <summary>When the item was first seen on vanilla's re-equip list (null: not seen there).</summary>
        internal static double? UnequippedSince(Item item) => item != null && unequippedSince.TryGetValue(item, out double since) ? since : null;

        /// <summary>
        /// Prefix of vanilla's AIController.TakeItem: a managed bot about to equip <paramref name="item"/> (into the hands, or
        /// worn) whose slot holds something vanilla can't move to a free backpack slot. That thing goes into a bag now, or a
        /// loose thing from the backpack slots does to make room; otherwise vanilla goes on as it would (drops it, or gives up).
        /// 2.23.1 (<see cref="Surgery.BeforeTake"/>): a surgeon's take that would drop one of the operation's tools for another
        /// is refused (false: vanilla's body is skipped, the take failed).
        /// </summary>
        public static bool TakeItemPrefix(AIController __instance, Item item, CharacterInventory targetInventory, bool equip, bool wear, bool allowSwapping, ref bool __result)
        {
            try
            {
                if (item == null || item.Removed || targetInventory == null || !Config.Enabled || !Config.IsAuthority) { return true; }
                var bot = __instance?.Character;
                if (bot == null || targetInventory.Owner != bot || !Config.IsManagedBot(bot)) { return true; }
                if (!Surgery.BeforeTake(bot, item, targetInventory))
                {
                    __result = false;
                    return false;
                }
                if (!Settings.Free || !equip || bot.LockHands) { return true; }
                // Already in one of its slots and allowed to swap: the old one takes its place (an outfit change of carried clothes).
                if (allowSwapping && item.ParentInventory == targetInventory) { return true; }
                // The same component vanilla picks (TakeItem): worn as clothing, or held.
                Pickable pickable = wear ? (Pickable)item.GetComponent<Wearable>() ?? item.GetComponent<Pickable>() : item.GetComponent<Holdable>();
                if (pickable == null) { return true; }
                foreach (var allowed in pickable.AllowedSlots)
                {
                    if (allowed.HasFlag(InvSlotType.Any)) { continue; }
                    bool hands = allowed == InvSlotType.RightHand || allowed == InvSlotType.LeftHand || allowed == (InvSlotType.RightHand | InvSlotType.LeftHand);
                    if (!wear && !hands) { continue; }
                    for (int i = 0; i < targetInventory.Capacity; i++)
                    {
                        var type = targetInventory.SlotTypes[i];
                        if (type == InvSlotType.None || type == InvSlotType.Any || !allowed.HasFlag(type)) { continue; }
                        var at = targetInventory.GetItemAt(i);
                        if (at == null || at == item || !at.IsInteractable(bot) || at.IsStuckInHandSlot) { continue; }
                        // Vanilla moves it to a free backpack slot itself.
                        if (at.AllowedSlots.Contains(InvSlotType.Any) && targetInventory.IsAnySlotAvailable(at)) { continue; }
                        FreeSlot(bot, item, at);
                    }
                }
            }
            catch (Exception e) { ModLog.Error("CarryLedger.TakeItem", e); }
            return true;
        }

        /// <summary>
        /// Makes room for <paramref name="wanted"/> where <paramref name="blocker"/> is: the blocker into a bag, or one loose
        /// thing from the backpack slots into a bag so the blocker has a slot. Also for features that equip by themselves
        /// (an outfit change). True if something moved.
        /// </summary>
        internal static bool FreeSlot(Character bot, Item wanted, Item blocker)
        {
            if (bot?.Inventory is not CharacterInventory || blocker == null || blocker.Removed) { return false; }
            // A bag with things in it isn't stuffed into another bag.
            if (blocker.HasTag(MobileContainer) || blocker.AllowedSlots.Contains(InvSlotType.Bag)) { return false; }
            string how = null;
            if (Pockets.TryPack(bot, blocker)) { how = $"收進 {blocker.Container?.Name}"; }
            else if (blocker.AllowedSlots.Contains(InvSlotType.Any) && Pockets.PackOne(bot, wanted, blocker) is Item moved)
            {
                how = $"先把 {moved.Name} 收進 {moved.Container?.Name}，{blocker.Name} 放背包格";
            }
            // 2.22.10.2 K2 (<CareFixes makeroom>): a surgeon's planned tool is never dropped for another one (the 12-21 ping-pong):
            // an unplanned item goes first (stowed, or last dropped), so vanilla's TakeItem moves the blocker into the freed slot.
            else if (blocker.AllowedSlots.Contains(InvSlotType.Any) && Surgery.RoomFor(bot, wanted, blocker) is string room)
            {
                how = $"{room}，{blocker.Name} 放背包格";
            }
            double now = Timing.TotalTime;
            var key = (bot, blocker.Prefab);
            bool log = !(freeLogged.TryGetValue(key, out double last) && now - last < FreeLogHold);
            if (log)
            {
                if (freeLogged.Count > 512) { freeLogged.Clear(); }
                freeLogged[key] = now;
            }
            if (how == null)
            {
                if (log) { Log($"{bot.Name} 換上 {wanted.Name} 失敗：{blocker.Name} 佔著，袋子和背包格都沒有位子（原版會把它放下或不換）", Color.Orange); }
                return false;
            }
            freed++;
            if (log) { Log($"{bot.Name} 換上 {wanted.Name} 失敗：{blocker.Name} 佔著 → 先收 {blocker.Name}（{how}）", Color.LightBlue); }
            return true;
        }
    }
}
