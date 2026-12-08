using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 口袋收納 (pockets). Vanilla bots never put anything into the bags they wear: a toolbelt, medicine belt, bandolier
    /// or backpack (or modded clothes with pockets) stays empty while tools, medicine and ammo fill the backpack slots.
    /// Once those are full the next pickup goes into the hands, and drawing a gun out there drops it (a magazine lost in
    /// the sea), and restocks wait for room that the bag had all along. Here a managed bot moves what it is meant to
    /// carry (its loadout, kit, job items, ammo for its gun, a spare tank: what tidying leaves on it) from its backpack
    /// slots into its own bags, the way a player drags them: into a bag only made for it first (ammo to the bandolier),
    /// then wherever it fits. Weapons and diving masks stay at hand; stray things stay in the slots for tidying to put
    /// away; nothing in its hands is touched. Vanilla looks inside bags when it needs a tool, medicine or ammo, so
    /// nothing gets lost. A few items per bot every couple of seconds. 2.20.7: tidying sees the bags too (the carry
    /// ledger), so what was packed and is no longer needed goes back instead of staying in the bag for good; an equip
    /// blocked by full slots packs one loose stack (<see cref="PackOne"/>).
    /// </summary>
    internal static class Pockets
    {
        internal static Module Register() => new Module("口袋收納") { Tick = Tick, Reset = Reset, Sections = new[] { new SettingsSection("Pockets", Settings.Load) } };

        /// <summary>&lt;Pockets&gt;: managed bots use the bags they carry.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
            }
        }

        private const double Interval = 2.0;
        private const int MaxPerTick = 4;
        private const double LogHold = 300.0;
        private static readonly Identifier MobileContainer = "mobilecontainer".ToIdentifier();
        private static readonly Identifier SmallItem = "smallitem".ToIdentifier();
        private static readonly Identifier MediumItem = "mediumitem".ToIdentifier();

        private static readonly Dictionary<Character, double> next = new Dictionary<Character, double>();
        private static readonly Dictionary<(Character, ItemPrefab), double> logged = new Dictionary<(Character, ItemPrefab), double>();
        private static int packed;

        public static void Reset()
        {
            next.Clear();
            logged.Clear();
            packed = 0;
        }

        /// <summary>Per bot, from the objective sort (cheap: every couple of seconds).</summary>
        public static void Tick(AIObjectiveManager manager, Character character)
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || character == null || !Config.IsManagedBot(character)) { return; }
            double now = Timing.TotalTime;
            if (next.TryGetValue(character, out double due) && now < due) { return; }
            if (next.Count > 256) { next.Clear(); }
            next[character] = now + Interval;
            if (character.IsDead || character.IsIncapacitated || character.LockHands || character.Inventory is not CharacterInventory inv) { return; }
            // Mid-way through moving things around: leave its inventory alone until that's done.
            var current = manager.CurrentObjective;
            if (current != null && current.GetSubObjectivesRecursive(includingSelf: true).Any(o =>
                o is AIObjectiveCleanupItem || o is AIObjectiveMoveItem || o is AIObjectiveContainItem || o is AIObjectiveLoadItem))
            {
                return;
            }
            Pack(character, inv, MaxPerTick, now);
        }

        /// <summary>Packs right away (no waiting for the next round): an escort making room for its kit. How many moved.</summary>
        internal static int PackNow(Character character, int max = 10)
        {
            if (!Settings.Enabled || character == null || character.IsDead || character.IsIncapacitated || character.LockHands || character.Inventory is not CharacterInventory inv) { return 0; }
            return Pack(character, inv, max, Timing.TotalTime);
        }

        private static int Pack(Character character, CharacterInventory inv, int max, double now)
        {
            var bags = Bags(character, inv);
            if (bags.Count == 0) { return 0; }
            HashSet<Item> kept = null;
            int moves = 0;
            for (int slot = 0; slot < inv.Capacity && moves < max; slot++)
            {
                if (inv.SlotTypes[slot] != InvSlotType.Any) { continue; }
                var stack = inv.GetItemsAt(slot).ToList();
                if (stack.Count == 0 || !Packable(stack[0], character)) { continue; }
                kept ??= Tidy.KeptFor(character);
                if (!kept.Contains(stack[0])) { continue; }
                foreach (var item in stack)
                {
                    if (moves >= max) { break; }
                    var bag = BestBag(bags, item);
                    if (bag == null) { break; }
                    if (!bag.Inventory.TryPutItem(item, character)) { break; }
                    moves++;
                    packed++;
                    Note(character, item, bag.Item, inv, now);
                }
            }
            return moves;
        }

        /// <summary>
        /// Room for the item without juggling it through the hands (vanilla then drops whatever is held, a gun out in
        /// the water): a backpack slot or a stack of it, or one of the bot's bags.
        /// </summary>
        internal static bool HasRoomFor(Character character, Item item)
        {
            if (character?.Inventory is not CharacterInventory inv || item == null || item.Removed) { return false; }
            if (item.AllowedSlots.Contains(InvSlotType.Any) && inv.IsAnySlotAvailable(item)) { return true; }
            return BestBag(Bags(character, inv), item) != null;
        }

        /// <summary>Empty slots in the bot's bags that take ordinary small items.</summary>
        internal static int FreeBagSlots(Character character)
        {
            if (character?.Inventory is not CharacterInventory inv) { return 0; }
            int free = 0;
            foreach (var bag in Bags(character, inv))
            {
                var kinds = bag.ContainableItemIdentifiers;
                if (kinds.Count > 0 && !kinds.Contains(SmallItem) && !kinds.Contains(MediumItem)) { continue; }
                for (int i = 0; i < bag.Inventory.Capacity; i++)
                {
                    if (bag.Inventory.GetItemAt(i) == null) { free++; }
                }
            }
            return free;
        }

        internal static int FreeAnySlots(CharacterInventory inv)
        {
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
            }
            return free;
        }

        /// <summary>
        /// The bot's own bags: anything carried directly in its inventory that holds small items and is meant to be
        /// carried full (vanilla's mobilecontainer tag: belts, bandoliers, backpacks, toolboxes) or is worn clothing with
        /// pockets; not diving gear (its slot is for the tank), not a weapon or tool with a magazine or fuel slot.
        /// </summary>
        internal static List<ItemContainer> Bags(Character character, CharacterInventory inv)
        {
            var bags = new List<ItemContainer>();
            foreach (var item in inv.AllItems)
            {
                if (item.ParentInventory != inv || item.Removed || DivingGear.IsDivingGear(item)) { continue; }
                var container = item.GetComponent<ItemContainer>();
                if (container?.Inventory == null || bags.Contains(container)) { continue; }
                // Not something that uses what goes in (a gene splicer or autoinjector injects it), nor a hidden slot.
                if (container.AutoInject || !container.DrawInventory || !container.AllowAccess) { continue; }
                // A toolbox is a bag even though it can be swung; worn clothes count unless they're a gun or a tool.
                bool worn = item.GetComponent<Wearable>() != null && character.HasEquippedItem(item) &&
                    item.GetComponent<RangedWeapon>() == null && item.GetComponent<RepairTool>() == null;
                if (!item.HasTag(MobileContainer) && !worn) { continue; }
                bags.Add(container);
            }
            return bags;
        }

        /// <summary>
        /// Loose in a backpack slot and fine in a bag: not a weapon (drawn in a hurry), not diving gear (put on in a
        /// hurry), not a bag itself, nothing the bot is to re-equip, nothing vanilla AI ignores.
        /// </summary>
        private static bool Packable(Item item, Character character)
        {
            // Tools with a fuel or battery slot (welder, cutter, lamp) go in the toolbelt like any tool; bags don't go in bags.
            if (item.Removed || item.HasTag(MobileContainer) || item.AllowedSlots.Contains(InvSlotType.Bag) || DivingGear.IsDivingGear(item)) { return false; }
            // A real weapon stays at hand. Syringes, wrenches and screwdrivers have a melee component too: those are packed.
            var facts = ItemCatalog.Of(item);
            if (Weapons.IsWeapon(item) && facts?.IsMedicine != true && (facts?.ToolTags.Count ?? 0) == 0) { return false; }
            if (item.IgnoreByAI(character) || character.HasEquippedItem(item)) { return false; }
            if (character.AIController is HumanAIController ai && ai.unequippedItems.Contains(item)) { return false; }
            return true;
        }

        /// <summary>Into one of the bot's own bags right away (kit picked up into full slots); false if none takes it.</summary>
        internal static bool TryPack(Character character, Item item)
        {
            if (character?.Inventory is not CharacterInventory inv || item == null || item.Removed) { return false; }
            var bag = BestBag(Bags(character, inv), item);
            return bag != null && bag.Inventory.TryPutItem(item, character);
        }

        /// <summary>
        /// One loose stack from the backpack slots into the bags, so the slot is free (an equip needs it for what was in the
        /// hands); never one of <paramref name="keep"/>. The item moved, or null if no stack fits whole.
        /// </summary>
        internal static Item PackOne(Character character, params Item[] keep)
        {
            if (!Settings.Enabled || character?.Inventory is not CharacterInventory inv) { return null; }
            var bags = Bags(character, inv);
            if (bags.Count == 0) { return null; }
            for (int slot = 0; slot < inv.Capacity; slot++)
            {
                if (inv.SlotTypes[slot] != InvSlotType.Any) { continue; }
                var stack = inv.GetItemsAt(slot).ToList();
                if (stack.Count == 0 || stack.Any(keep.Contains) || !Packable(stack[0], character) || BestBag(bags, stack[0]) == null) { continue; }
                foreach (var item in stack)
                {
                    var bag = BestBag(bags, item);
                    if (bag == null || !bag.Inventory.TryPutItem(item, character)) { break; }
                    packed++;
                }
                if (inv.GetItemAt(slot) == null) { return stack[0]; }
            }
            return null;
        }

        /// <summary>A bag only made for this kind of item (the bandolier for ammo) first, then the one with most room.</summary>
        private static ItemContainer BestBag(List<ItemContainer> bags, Item item)
        {
            ItemContainer best = null;
            float bestScore = 0f;
            foreach (var bag in bags)
            {
                if (bag.Item.Removed || !bag.Inventory.CanBePut(item) || !bag.ShouldBeContained(item, out _)) { continue; }
                // A spare tank only counts as one in a proper bag (loose or in a mobilecontainer), not in a shirt pocket.
                if (item.HasTag(Tags.OxygenSource) && !bag.Item.HasTag(MobileContainer)) { continue; }
                // Made for a few kinds of things (the bandolier: ammo, grenades) rather than any small item.
                var kinds = bag.ContainableItemIdentifiers;
                bool restricted = kinds.Count > 0 && !kinds.Contains(SmallItem) && !kinds.Contains(MediumItem);
                int free = 0;
                for (int i = 0; i < bag.Inventory.Capacity; i++)
                {
                    if (bag.Inventory.GetItemAt(i) == null) { free++; }
                }
                // Joining a stack of the same thing beats an empty slot.
                bool stacks = bag.Inventory.AllItems.Any(i => i.Prefab == item.Prefab);
                float score = (restricted ? 100f : 1f) + (stacks ? 50f : 0f) + free;
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = bag;
            }
            return best;
        }

        private static void Note(Character character, Item item, Item bag, CharacterInventory inv, double now)
        {
            var key = (character, item.Prefab);
            if (logged.TryGetValue(key, out double last) && now - last < LogHold) { return; }
            if (logged.Count > 1024) { logged.Clear(); }
            logged[key] = now;
            int free = 0;
            for (int i = 0; i < inv.Capacity; i++)
            {
                if (inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemAt(i) == null) { free++; }
            }
            DebugConsole.NewMessage($"[CWP 口袋] {character.Name} 把 {item.Name} 收進身上的 {bag.Name}（背包空位 {free}）", Color.LightBlue);
        }

        public static string Summary() => (!Settings.Enabled ? "口袋收納：關閉" : $"口袋收納：本回合收進袋子 {packed} 件") + $"｜{CarryLedger.Summary()}";
    }
}
