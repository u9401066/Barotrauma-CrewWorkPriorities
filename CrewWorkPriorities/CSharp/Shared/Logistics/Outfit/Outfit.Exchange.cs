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
            if ((Armory.LeftBe(a) ?? Armory.LeftBe(b)) is string left) { return left; }
            if (his == null || theirs == null || a.Inventory?.GetItemInLimbSlot(slot) != his || b.Inventory?.GetItemInLimbSlot(slot) != theirs) { return "身上穿的已經不一樣了"; }
            if (!Settings.Enabled || !Settings.Yield || !CanTakeOff(his, a) || !CanTakeOff(theirs, b) ||
                (slot == InvSlotType.Bag && (Tidy.IsGiven(his, a) || Tidy.IsGiven(theirs, b)))) { return $"{b.Name} 不能換"; }
            if (HomeScope.PlaceOf(a.Submarine) != HomeScope.PlaceOf(b.Submarine)) { return $"{b.Name} 到碼頭另一邊去了"; }
            if (!Teammate(b, a) || a.LockHands || b.LockHands) { return $"{b.Name} 不能換"; }
            if (HasTrip(b) || CombatGear.Busy(a) || CombatGear.Busy(b) || CombatGear.Holds(b, slot)) { return $"{b.Name} 正在換裝"; }
            if (HumanAIController.HasDivingSuit(a, 0f, requireOxygenTank: false) || HumanAIController.HasDivingSuit(b, 0f, requireOxygenTank: false)) { return "有人穿著潛水衣"; }
            return packs && (Pack(a, his, theirs) == null || Pack(b, theirs, his) == null) ? "兩邊口袋裡的東西放不下" : null;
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
            foreach (var bag in Pockets.Bags(who, worn).Where(b => SeparatePocket(b.Item, from, to)).Select(b => b.Inventory))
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
            his = a.Inventory?.GetItemInLimbSlot(slot);
            if (WhyNoExchange(a, b, slot, his, theirs) is string why) { return why; }
            var before = (Snapshot(a, his, theirs), Snapshot(b, his, theirs));
            var moves = Pack(a, his, theirs).Concat(Pack(b, theirs, his)).ToList();
            var known = (CarryLedger.Remember(a), CarryLedger.Remember(b));
            var all = moves.SelectMany(m => m.Stack).Append(his).Append(theirs).ToList();
            all.ForEach(TakeOut);
            bool done = Wear(a, theirs, slot) && Wear(b, his, slot) && moves.TrueForAll(m => PutAll(m, m.To, m.ToSlot));
            if (!done)
            {
                all.ForEach(TakeOut);
                Wear(a, his, slot);
                Wear(b, theirs, slot);
                moves.ForEach(m => PutAll(m, m.From, m.FromSlot));
            }
            Conserve(a, before.Item1);
            Conserve(b, before.Item2);
            known.Item1();
            known.Item2();
            return done ? null : "換到一半放不回去，都還原了";
        }

        /// <summary>Out of its inventory for the moment of the swap; whose it is stays with it (HomeScope's record).</summary>
        private static void TakeOut(Item item)
        {
            if (HomeScope.Station != null && !HomeScope.Recorded(item, out _)) { HomeScope.Record(item, HomeScope.Origin(item, quiet: true)); }
            item.Drop(null, createNetworkEvent: false, setTransform: false);
        }

        /// <summary>Puts it on in the (empty) slot.</summary>
        private static bool Wear(Character who, Item item, InvSlotType slot) =>
            who.Inventory.TryPutItem(item, who, new List<InvSlotType> { slot }) && who.Inventory.GetItemInLimbSlot(slot) == item;

        /// <summary>The whole stack into one slot (a stack with a used one in it stays a stack).</summary>
        private static bool PutAll(Move m, Inventory into, int slot) =>
            m.Stack.TrueForAll(i => into.TryPutItem(i, slot, allowSwapping: false, allowCombine: false, m.Who, ignoreCondition: true));
    }
}
