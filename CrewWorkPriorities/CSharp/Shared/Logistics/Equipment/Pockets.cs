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
    internal static partial class Pockets
    {
        internal static Module Register() => new Module("口袋收納") { Tick = Tick, Sections = new[] { new SettingsSection("Pockets", Settings.Load) } };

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
        private static readonly Identifier Medical = "medical".ToIdentifier();
        private static readonly Identifier Surgical = "surgerytool".ToIdentifier();

        private static Dictionary<Character, double> next => Mine.next;
        private static Dictionary<(Character, ItemPrefab), double> logged => Mine.logged;
        private static ref int packed => ref Mine.packed;

        /// <summary>Per bot, from the objective sort (cheap: every couple of seconds).</summary>
        public static void Tick(AIObjectiveManager manager, Character character)
        {
            if (!Settings.Enabled || !Config.Enabled || !Config.IsAuthority || character == null || !Config.IsManagedBot(character)) { return; }
            double now = GameClock.Now;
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
            return Pack(character, inv, max, GameClock.Now);
        }

        private static int Pack(Character character, CharacterInventory inv, int max, double now)
        {
            var bags = PackingBags(character, inv);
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
                    if (moves >= max || !kept.Contains(item) || !Packable(item, character)) { break; }
                    var bag = BestBag(bags, item, out int at);
                    if (!Put(bag, item, at, character)) { break; }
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
            return Settings.Enabled && BestBag(PackingBags(character, inv), item, out _) != null;
        }

        /// <summary>Empty slots in the bot's bags that take ordinary small items.</summary>
        internal static int FreeBagSlots(Character character)
        {
            if (!Settings.Enabled || character?.Inventory is not CharacterInventory inv) { return 0; }
            int free = 0;
            foreach (var bag in PackingBags(character, inv))
            {
                for (int i = 0; i < bag.Inventory.Capacity; i++)
                {
                    if (bag.Inventory.GetItemAt(i) == null && Storage.Ordinary(bag, i)) { free++; }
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
        /// Admit portable field kits by the supplies their slots accept. Never open a tool's cell, a gun's
        /// magazine or an injector as storage. Clothing has pockets only while worn.
        /// </summary>
        internal static ItemContainer Pocket(Item item, Character wearer)
        {
            if (item == null || item.Removed || item.GetComponent<ItemContainer>() is not ItemContainer c ||
                c.Inventory == null || c.Inventory.Locked || c.AutoInject || !c.DrawInventory || !c.AllowAccess || DivingGear.IsDivingGear(item) ||
                item.GetComponent<RangedWeapon>() != null || item.GetComponent<RepairTool>() != null ||
                item.GetComponent<Projectile>() != null) { return null; }
            if (item.HasTag(MobileContainer)) { return c; }
            if (item.GetComponent<Wearable>() != null) { return wearer != null && wearer.HasEquippedItem(item) ? c : null; }
            if (c.Inventory.Capacity < 3 || !item.AllowedSlots.Contains(InvSlotType.Any)) { return null; }
            var tags = c.ContainableItemIdentifiers;
            return tags.Contains(Medical) || tags.Contains(Surgical) ? c : null;
        }

        /// <summary>A claimed item is not a spare, even in a kit, or inside something else offered for loan.</summary>
        internal static bool Protected(Character bot, Item item, bool packing = false) => Protected(bot, item, packing, null);

        private static bool Protected(Character bot, Item item, bool packing, AIObjective ownRun, bool namedUpgrade = false) =>
            bot == null || item == null || item.Removed || item.Illegitimate || item.OrderedToBeIgnored || item.NonInteractable || item.HiddenInGame || item.IsSalvageMissionItem ||
            Tidy.IsGiven(item, bot) || (!namedUpgrade && Precious.IsPrecious(item)) || HeldForDuty(bot, item, packing, false, ownRun);

        /// <summary>
        /// Open only pockets that packing can actually use. A medicine kit can be inside a belt, but
        /// neither a hidden magazine, a tool socket nor a tank in a suit becomes a pocket by nesting it.
        /// </summary>
        internal static bool Accessible(Character bot, Item item)
        {
            if (bot?.Inventory == null || item == null || item.Removed || item.GetRootInventoryOwner() != bot || !item.HasAccess(bot)) { return false; }
            for (var inside = item; inside.Container is Item bag; inside = inside.Container)
            {
                if (Pocket(bag, bot) is not ItemContainer pocket || inside.ParentInventory != pocket.Inventory ||
                    !pocket.HasRequiredItems(bot, addMessage: false)) { return false; }
            }
            return true;
        }

        /// <summary>The contents of a packed tool travel with it. Never strip a gift or a supply for another job.</summary>
        internal static bool CanOffer(Character bot, Item item) => CanOffer(bot, item, null);

        /// <summary>Only the claiming task can use its pickup. Other claims, bags and contents stay protected.</summary>
        internal static bool CanOffer(Character bot, Item item, AIObjective ownRun) => MayMove(bot, item, ownRun, false);

        /// <summary>Reserved special tools stay with their crisis. A tag alone never opts into a precious tool.</summary>
        internal static bool UpgradeAllowed(bool precious, bool named, bool hasHome) => !precious || (named && !hasHome);

        /// <summary>An explicitly requested tool can be accepted or returned by its fetch trip, never lent on that basis.</summary>
        internal static bool CanUseUpgrade(Character bot, Item item, AIObjective ownRun, GearEntry entry) =>
            ownRun is AIObjectiveGetItem fetch && item != null && (fetch.TargetItem == null || fetch.TargetItem == item) &&
            UpgradeAllowed(Precious.IsPrecious(item), entry.Items.Contains(item.Prefab.Identifier), Precious.HasHome(item)) &&
            MayMove(bot, item, ownRun, entry.Items.Contains(item.Prefab.Identifier));

        private static bool MayMove(Character bot, Item item, AIObjective ownRun, bool namedUpgrade)
        {
            if (ownRun is AIObjectiveFabricate run && (run.Started || run.Abandon ||
                !run.Ingredients.Any(i => ReferenceEquals(i, item)))) { return false; }
            if (bot?.Inventory == null || item == null || item.Removed || bot.HeldItems.Contains(item) ||
                bot.HasEquippedItem(item) || ItemBans.Banned(item.Prefab) || Protected(bot, item, false, ownRun, namedUpgrade) || !Accessible(bot, item)) { return false; }
            for (var bag = item.Container; bag != null; bag = bag.Container)
            {
                if (bot.HeldItems.Contains(bag) || Protected(bot, bag)) { return false; }
            }
            return item.OwnInventory == null || item.OwnInventory.FindItem(i => Protected(bot, i), recursive: true) == null;
        }

        /// <summary>One level of inserts, after the carried bags. The return ledger can look deeper for stray cargo.</summary>
        internal static List<ItemContainer> Bags(Character character, CharacterInventory inv)
        {
            var bags = new List<ItemContainer>();
            void Add(Inventory source, Character wearer)
            {
                foreach (var item in source.AllItems)
                {
                    if (bags.Count >= 32) { break; }
                    if (item.ParentInventory == source && Pocket(item, wearer) is ItemContainer bag && !bags.Contains(bag) &&
                        bag.HasRequiredItems(character, addMessage: false)) { bags.Add(bag); }
                }
            }
            Add(inv, character);
            int direct = bags.Count;
            for (int i = 0; i < direct; i++) { Add(bags[i].Inventory, null); }
            return bags;
        }

        /// <summary>
        /// Loose in a backpack slot and fine in a bag: not a weapon (drawn in a hurry), not diving gear (put on in a
        /// hurry), not a bag itself, nothing the bot is to re-equip, nothing vanilla AI ignores.
        /// </summary>
        private static bool BagCargo(Item item)
        {
            // Tools with a fuel or battery slot (welder, cutter, lamp) go in the toolbelt like any tool; bags don't go in bags.
            if (item.Removed || Pocket(item, null) != null || item.HasTag(MobileContainer) || Surgery.Keeps(item) || item.AllowedSlots.Contains(InvSlotType.Bag) || DivingGear.IsDivingGear(item)) { return false; }
            // A real weapon stays at hand. Syringes, wrenches and screwdrivers have a melee component too: those are packed.
            if (!Weapons.IsWeapon(item)) { return true; }
            var facts = ItemCatalog.Of(item);
            return facts?.IsMedicine == true || (facts?.ToolTags.Count ?? 0) > 0;
        }

        /// <summary>Automatic tidying also leaves the hands and items vanilla intends to equip alone.</summary>
        private static bool Packable(Item item, Character character)
        {
            if (!BagCargo(item) || item.IgnoreByAI(character) || character.HasEquippedItem(item) || KeepInPlace(character, item)) { return false; }
            if (character.AIController is HumanAIController ai && ai.unequippedItems.Contains(item)) { return false; }
            return true;
        }

        /// <summary>Into one of the bot's own bags right away (kit picked up into full slots); false if none takes it.</summary>
        internal static bool TryPack(Character character, Item item)
        {
            if (character?.Inventory is not CharacterInventory inv || item == null || item.Removed) { return false; }
            if (!Settings.Enabled) { return false; }
            // An explicit hand release may still need the bag to avoid dropping the held item.
            if (item.ParentInventory == inv && !character.HasEquippedItem(item) && KeepInPlace(character, item)) { return false; }
            var bag = BestBag(PackingBags(character, inv), item, out int at);
            return Put(bag, item, at, character);
        }

        /// <summary>
        /// One loose stack from the backpack slots into the bags, so the slot is free (an equip needs it for what was in the
        /// hands); never one of <paramref name="keep"/>. The item moved, or null if no stack fits whole.
        /// </summary>
        internal static Item PackOne(Character character, params Item[] keep)
        {
            if (!Settings.Enabled || character?.Inventory is not CharacterInventory inv) { return null; }
            var bags = PackingBags(character, inv);
            if (bags.Count == 0) { return null; }
            for (int slot = 0; slot < inv.Capacity; slot++)
            {
                if (inv.SlotTypes[slot] != InvSlotType.Any) { continue; }
                var stack = inv.GetItemsAt(slot).ToList();
                if (stack.Count == 0 || stack.Any(keep.Contains) || stack.Any(i => !Packable(i, character)) || BestBag(bags, stack[0], out _) == null) { continue; }
                foreach (var item in stack)
                {
                    var bag = BestBag(bags, item, out int at);
                    if (!Put(bag, item, at, character)) { break; }
                    packed++;
                }
                if (inv.GetItemAt(slot) == null) { return stack[0]; }
            }
            return null;
        }

        private static bool Put(ItemContainer bag, Item item, int slot, Character character) =>
            bag != null && bag.Inventory.TryPutItem(item, slot, allowSwapping: false, allowCombine: false, user: character)
            && item.ParentInventory == bag.Inventory;

        /// <summary>Use the same actual slot for planning and placement. Fill matching stacks and dedicated slots first.
        /// Prefer a dedicated insert to a mixed bag, preserving ordinary slots for supplies that need them.</summary>
        private static ItemContainer BestBag(List<ItemContainer> bags, Item item, out int at, bool emptyOnly = false)
        {
            at = -1;
            if (!BagCargo(item)) { return null; }
            ItemContainer best = null;
            int bestScore = -1;
            foreach (var bag in bags)
            {
                if (bag.Item.Removed || bag.Item == item || bag.Item.Container == item || item.ParentInventory == bag.Inventory ||
                    !bag.ShouldBeContained(item, out _) || !bag.Inventory.CanBePut(item)) { continue; }
                if (item.HasTag(Tags.OxygenSource) && !bag.Item.HasTag(MobileContainer)) { continue; }
                int score = -1, slot = -1;
                bool mixed = false;
                for (int i = 0; i < bag.Inventory.Capacity; i++)
                {
                    bool ordinary = Storage.Ordinary(bag, i);
                    mixed |= ordinary;
                    var first = bag.Inventory.GetItemAt(i);
                    if (!SlotAllowed(InvSlotType.Any, first != null, emptyOnly, first?.Prefab == item.Prefab) ||
                        !bag.Inventory.CanBePutInSlot(item, i)) { continue; }
                    int rank = (ordinary ? 0 : 4) + (first == null ? 0 : 2);
                    if (rank > score) { score = rank; slot = i; }
                }
                if (slot < 0) { continue; }
                if (!mixed) { score++; }
                if (score <= bestScore) { continue; }
                bestScore = score;
                best = bag;
                at = slot;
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
            Log.Line($"[CWP 口袋] {character.Name} 把 {item.Name} 收進身上的 {bag.Name}（背包空位 {free}）", Color.LightBlue);
        }

        public static string Summary() => (!Settings.Enabled ? "口袋收納：關閉" : $"口袋收納：本回合收進袋子 {packed} 件") + $"｜{CarryLedger.Summary()}";
    }
}
