using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.26.2: two bots swap what both of them wear in one slot (the medical backpack an assistant wore for the medic's ordinary
    /// one). Until then a worn thing changed hands only by way of a cabinet, and only when something else for the giver lay about.
    /// Each keeps his own things: where all of both pockets' contents go is planned first (<see cref="PackPlan"/>), then everything
    /// changes places at once, or nothing does. Who swaps with whom is <see cref="TryYield"/>'s to decide; the walk is
    /// <see cref="AIObjectiveChangeClothes"/>.
    /// </summary>
    internal static partial class Outfit
    {
        /// <summary>One stack of somebody's pockets on its way: from where, to where (an inventory and its slot).</summary>
        private readonly struct Move
        {
            public readonly Character Who;
            public readonly List<Item> Stack;
            public readonly Inventory From, To;
            public readonly int FromSlot, ToSlot;

            /// <summary>Builds the move.</summary>
            public Move(Character who, List<Item> stack, Inventory from, int fromSlot, Inventory to, int toSlot)
            {
                Who = who;
                Stack = stack;
                From = from;
                FromSlot = fromSlot;
                To = to;
                ToSlot = toSlot;
            }
        }

        /// <summary>Why the two can't swap what they wear in the slot now (null: they can): the state of both, and with <paramref name="packs"/> room for both pockets' contents.</summary>
        internal static string WhyNoExchange(Character a, Character b, InvSlotType slot, Item his, Item theirs, bool packs = true)
        {
            if (!ExchangeCrew(a, b)) { return "身上穿的已經不一樣了"; }
            if ((Armory.LeftBe(a) ?? Armory.LeftBe(b)) is string left) { return left; }
            if (his == null || theirs == null || a.Inventory?.GetItemInLimbSlot(slot) != his || b.Inventory?.GetItemInLimbSlot(slot) != theirs) { return "身上穿的已經不一樣了"; }
            if (!Settings.Enabled || !Settings.Yield || !CanTakeOff(his, a) || !CanTakeOff(theirs, b) ||
                Tidy.IsGiven(his, a) || Tidy.IsGiven(theirs, b) || !FreeToTrade(a, his) || !FreeToTrade(b, theirs)) { return $"{b.Name} 不能換"; }
            if (HomeScope.PlaceOf(a.Submarine) != HomeScope.PlaceOf(b.Submarine)) { return $"{b.Name} 到碼頭另一邊去了"; }
            if (!Teammate(b, a, walking: !packs) || a.LockHands || b.LockHands) { return $"{b.Name} 不能換"; }
            if (HasTrip(b) || CombatGear.Holds(a, slot) || CombatGear.Busy(a) || CombatGear.Busy(b) || CombatGear.Holds(b, slot)) { return $"{b.Name} 正在換裝"; }
            if (HumanAIController.HasDivingSuit(a, 0f, requireOxygenTank: false) || HumanAIController.HasDivingSuit(b, 0f, requireOxygenTank: false)) { return "有人穿著潛水衣"; }
            return packs && (Pack(a, his, theirs) == null || Pack(b, theirs, his) == null) ? "兩邊口袋裡的東西放不下" : null;
        }

        private static bool ExchangeCrew(Character a, Character b) => a?.Inventory != null && b?.Inventory != null && a != b &&
            !a.Inventory.Locked && !b.Inventory.Locked && !a.Removed && !b.Removed && !a.IsDead && !b.IsDead &&
            !a.IsIncapacitated && !b.IsIncapacitated && !a.IsPlayer && !b.IsPlayer &&
            HandOverRules.Pair(a.TeamID == b.TeamID, Config.IsManagedBot(a), Config.IsManagedBot(b), false, false);

        /// <summary>Also check secondary containers: a garment can have more than one inventory.</summary>
        private static bool FreeToTrade(Character who, Item gear)
        {
            if (gear.Removed || gear.ParentInventory != who.Inventory || gear.OrderedToBeIgnored || gear.IsSalvageMissionItem ||
                gear.IsStuckInHandSlot || gear.Illegitimate || ItemBans.Banned(gear.Prefab)) { return false; }
            foreach (var pocket in gear.GetComponents<ItemContainer>())
            {
                if (pocket.Inventory == null || pocket.Inventory.Locked ||
                    pocket.Inventory.FindItem(i => Pockets.Protected(who, i) || i.IsStuckInHandSlot ||
                        AIObjectiveHandOver.Committed(who, i), recursive: true) != null) { return false; }
            }
            return true;
        }

        /// <summary>
        /// Where the contents of what <paramref name="who"/> wears (<paramref name="from"/>) go when he wears <paramref name="to"/> instead:
        /// its pockets (as if empty: its owner takes his things along), then free places in his other bags and his backpack slots.
        /// Null: not everything fits.
        /// </summary>
        private static List<Move> Pack(Character who, Item from, Item to)
        {
            var stacks = new List<(List<Item> Stack, Inventory In, int Slot)>();
            foreach (var c in from.GetComponents<ItemContainer>())
            {
                for (int i = 0; i < c.Inventory.Capacity; i++)
                {
                    var stack = c.Inventory.GetItemsAt(i).ToList();
                    if (stack.Count > 0) { stacks.Add((stack, c.Inventory, i)); }
                }
            }
            var places = new List<(Inventory In, int Slot, ItemContainer New)>();
            foreach (var c in to.GetComponents<ItemContainer>().Where(Open))
            {
                for (int i = 0; i < c.Inventory.Capacity; i++) { places.Add((c.Inventory, i, c)); }
            }
            // A slot for medicine or rounds only first: the ordinary ones stay free for what fits nowhere else.
            places = places.OrderBy(p => Takes(p.New, probes?[0], p.Slot)).ToList();
            if (who.Inventory is not CharacterInventory worn) { return null; }
            foreach (var bag in Pockets.PackingBags(who, worn).Where(b => SeparatePocket(b.Item, from, to)).Select(b => b.Inventory))
            {
                for (int i = 0; i < bag.Capacity; i++) { if (bag.IsSlotEmpty(i)) { places.Add((bag, i, null)); } }
            }
            for (int i = 0; i < worn.Capacity; i++) { if (worn.SlotTypes[i] == InvSlotType.Any && worn.IsSlotEmpty(i)) { places.Add((worn, i, null)); } }
            bool Fits(int s, int p)
            {
                var item = stacks[s].Stack[0];
                var (into, slot, fresh) = places[p];
                return (fresh != null ? fresh.CanBeContained(item, slot) : into.CanBePutInSlot(item, slot)) &&
                    into.HowManyCanBePut(item.Prefab, slot, null, ignoreItemsInSlot: true) >= stacks[s].Stack.Count;
            }
            var plan = PackPlan.Fit(stacks.Count, places.Count, Fits);
            return plan?.Select((p, s) => new Move(who, stacks[s].Stack, stacks[s].In, stacks[s].Slot, places[p].In, places[p].Slot)).ToList();
        }

        /// <summary>
        /// The swap itself, the two beside each other. All or nothing: whatever fails, both wear and carry what they did before. What
        /// each keeps stays known as it was (a player's gift, a lent tool, who wants it kept: the carry ledger). Null on success.
        /// </summary>
        internal static string Exchange(Character a, Character b, InvSlotType slot, Item theirs, out Item his)
        {
            his = a?.Inventory?.GetItemInLimbSlot(slot);
            if (WhyNoExchange(a, b, slot, his, theirs) is string why) { return why; }
            var original = his;
            var before = (Snapshot(a, original, theirs), Snapshot(b, original, theirs));
            var left = Pack(a, original, theirs);
            var right = Pack(b, theirs, original);
            if (left == null || right == null) { return "兩邊口袋裡的東西放不下"; }
            var moves = left.Concat(right).ToList();
            var all = moves.SelectMany(m => m.Stack).Append(original).Append(theirs).ToList();
            if (all.Distinct().Count() != all.Count || !moves.TrueForAll(m => InSlot(m, false))) { return "身上穿的已經不一樣了"; }
            var known = (CarryLedger.Remember(a), CarryLedger.Remember(b));

            bool Correct(bool swapped) =>
                a.Inventory.GetItemInLimbSlot(slot) == (swapped ? theirs : original) &&
                b.Inventory.GetItemInLimbSlot(slot) == (swapped ? original : theirs) &&
                moves.TrueForAll(m => InSlot(m, swapped)) &&
                before.Item1.TrueForAll(i => !i.Removed && i.GetRootInventoryOwner() == a) &&
                before.Item2.TrueForAll(i => !i.Removed && i.GetRootInventoryOwner() == b);

            bool Apply() => all.TrueForAll(i => i.GetRootInventoryOwner() is Character owner && (owner == a || owner == b) && TakeOut(i)) &&
                Wear(a, theirs, slot) && Wear(b, original, slot) &&
                moves.TrueForAll(m => PutAll(m, m.To, m.ToSlot));

            bool RollBack()
            {
                // Restore every item, including the remainder of a stack after a failed slot insertion.
                foreach (var item in all)
                {
                    if (item.Removed || item.ParentInventory == null) { continue; }
                    if (item.GetRootInventoryOwner() is Character holder && holder != a && holder != b) { continue; }
                    TakeOut(item);
                }
                RecoverWear(a, original, slot);
                RecoverWear(b, theirs, slot);
                foreach (var m in moves)
                {
                    foreach (var item in m.Stack)
                    {
                        if (item.Removed || item.ParentInventory != null) { continue; }
                        m.From.TryPutItem(item, m.FromSlot, allowSwapping: false, allowCombine: false, m.Who, ignoreCondition: true);
                    }
                }
                return Correct(false);
            }

            try
            {
                var result = HandOverRules.Exchange(Apply, () => Correct(true), RollBack);
                if (result == HandOverRules.Result.Complete) { return null; }
                if (result == HandOverRules.Result.Restored) { return "換到一半放不回去，都還原了"; }
                return "身上穿的已經不一樣了";
            }
            finally
            {
                // Never take an item back out of a third party's inventory, even if another mod moved it in a callback.
                Conserve(a, before.Item1.FindAll(i => i.ParentInventory == null));
                Conserve(b, before.Item2.FindAll(i => i.ParentInventory == null));
                known.Item1();
                known.Item2();
            }
        }

        private static bool InSlot(Move m, bool destination)
        {
            var inv = destination ? m.To : m.From;
            int at = destination ? m.ToSlot : m.FromSlot;
            return m.Stack.TrueForAll(i => !i.Removed && i.ParentInventory == inv &&
                i.GetRootInventoryOwner() == m.Who && inv.GetItemsAt(at).Contains(i));
        }

        private static void RecoverWear(Character who, Item item, InvSlotType slot)
        {
            if (item.Removed || item.ParentInventory != null || Wear(who, item, slot)) { return; }
            bool back = item.GetRootInventoryOwner() == who || who.Inventory.TryPutItem(item, who, CharacterInventory.AnySlot);
            CombatGear.NoteStray(who, item, "地上", back);
        }

        /// <summary>Out of its inventory for the moment of the swap; whose it is stays with it (HomeScope's record).</summary>
        private static bool TakeOut(Item item)
        {
            if (item.Removed) { return false; }
            if (HomeScope.Station != null && !HomeScope.Recorded(item, out _)) { HomeScope.Record(item, HomeScope.Origin(item, quiet: true)); }
            item.Drop(null, createNetworkEvent: false, setTransform: false);
            return !item.Removed && item.ParentInventory == null;
        }

        /// <summary>Puts it on in the (empty) slot.</summary>
        private static bool Wear(Character who, Item item, InvSlotType slot) =>
            !item.Removed && item.ParentInventory == null && who.Inventory.GetItemInLimbSlot(slot) == null &&
            who.Inventory.TryPutItem(item, who, new List<InvSlotType> { slot }) && who.Inventory.GetItemInLimbSlot(slot) == item;

        /// <summary>The whole stack into one slot (a stack with a used one in it stays a stack).</summary>
        private static bool PutAll(Move m, Inventory into, int slot) =>
            m.Stack.TrueForAll(i => !i.Removed && i.ParentInventory == null &&
                into.TryPutItem(i, slot, allowSwapping: false, allowCombine: false, m.Who, ignoreCondition: true));
    }
}
