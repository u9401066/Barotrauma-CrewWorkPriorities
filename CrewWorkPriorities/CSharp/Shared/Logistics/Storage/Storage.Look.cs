// 2.26.0 (speed, no change of behaviour): in 6 of the 13 performance lines of the played evening of 12-22 the longest call was the
// restock pass (排程：補貨、穿戴與收納, 22 to 73 ms). The log says no more; a benchmark points to the gathering look at its end (200
// cabinets: 21 to 42 ms and 15 MB of garbage in one call): for up to 40 stacks, every cabinet of the home was asked every question
// again, most of them by vanilla once per slot of the cabinet. The same questions in a cheaper order, each asked once: same answers.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What a cabinet is asked for every item put away, and the look that asks it for many items at once.</summary>
    internal static partial class Storage
    {
        /// <summary>
        /// One look over many items for one bot, within one tick (<see cref="FindGather"/>): what doesn't depend on the item (can
        /// the bot open the cabinet, is it a place to put things) is asked once per cabinet. Outside of a look it is asked anew
        /// every time.
        /// </summary>
        private static class Look
        {
            /// <summary>The bot that looks (null: no look under way) and the home place it looks at.</summary>
            private static Character bot;
            private static HomePlace place;
            /// <summary>The answers of this look, by cabinet.</summary>
            private static readonly Dictionary<Item, bool> access = new Dictionary<Item, bool>(), open = new Dictionary<Item, bool>();

            /// <summary>The look starts.</summary>
            public static void Begin(Character who, HomePlace where)
            {
                access.Clear();
                open.Clear();
                bot = who;
                place = where;
            }

            /// <summary>The look is over: nothing of it is kept.</summary>
            public static void End()
            {
                bot = null;
                access.Clear();
                open.Clear();
            }

            /// <summary>Vanilla's Item.HasAccess.</summary>
            public static bool Access(Item cabinet, Character who)
            {
                if (who != bot) { return cabinet.HasAccess(who); }
                return access.TryGetValue(cabinet, out bool yes) ? yes : access[cabinet] = cabinet.HasAccess(who);
            }

            /// <summary><see cref="OpenTo"/>.</summary>
            public static bool Open(Item cabinet, Character who, HomePlace? where)
            {
                if (who != bot || where != place) { return OpenTo(cabinet, who, where); }
                return open.TryGetValue(cabinet, out bool yes) ? yes : open[cabinet] = OpenTo(cabinet, who, where);
            }
        }

        /// <summary>
        /// How many of the prefab's items lie in the inventory, and its first empty slot (-1: none). A slot holds one kind only
        /// (vanilla's Inventory.ItemSlot), so its first item stands for all. 2.26.0: no LINQ (one gathering look asks this of every
        /// cabinet for up to 40 stacks: 15 MB of garbage in one call).
        /// </summary>
        private static int CountIn(Inventory inv, ItemPrefab prefab, out int empty)
        {
            int count = 0;
            empty = -1;
            for (int i = 0; i < inv.slots.Length; i++)
            {
                var items = inv.slots[i].Items;
                if (items.Count == 0) { if (empty < 0) { empty = i; } }
                else if (items[0]?.Prefab == prefab) { count += items.Count; }
            }
            return count;
        }

        /// <summary>The inventory has room for the item (vanilla's CanBePut: some slot takes it), the slot known to be <paramref name="empty"/> asked first.</summary>
        private static bool Fits(Inventory inv, Item item, int empty) => (empty >= 0 && inv.CanBePutInSlot(item, empty)) || inv.CanBePut(item);

        /// <summary>
        /// The container has room for the item: vanilla's Inventory.CanBePut, its answer in every case. Vanilla goes through all slots
        /// and asks each one's labels first; a full cabinet, or one for other things (most of a home's), is told apart without that.
        /// </summary>
        private static bool HasRoom(ItemContainer container, Item item)
        {
            int count = CountIn(container.Inventory, item.Prefab, out int empty);
            return (count > 0 || empty >= 0) && TakesKind(container, item) && Fits(container.Inventory, item, empty);
        }

        /// <summary>
        /// Some slot of the container is for this kind of thing (vanilla's containable labels). False: neither ShouldBeContained nor
        /// CanBePut can say yes. Vanilla asks the same labels again for each of the cabinet's slots; they are asked once here (a
        /// container with sub-containers has several sets: left to vanilla).
        /// </summary>
        private static bool TakesKind(ItemContainer container, Item item)
        {
            if (!MayStoreOnCargo(container.Item, item)) { return false; }
            if (container.HasSubContainers || container.ContainableItems is not { Count: > 0 } labels) { return true; }
            foreach (var label in labels) { if (label.MatchesItem(item)) { return true; } }
            return false;
        }
    }
}
