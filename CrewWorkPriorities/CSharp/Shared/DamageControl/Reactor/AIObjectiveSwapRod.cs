using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Takes the spare rod to the reactor and, standing at it, swaps it for the worn one in a single frame (without a spare:
    /// just takes the rod out). Everything is checked again right before the swap; if the new rod doesn't go in, the old
    /// one goes back. Spent rods are cleared out on the same visit; what comes out is put away.
    /// </summary>
    internal sealed class AIObjectiveSwapRod : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp swap rod".ToIdentifier();
        public override bool AllowInAnySub => true;

        public readonly Item Spare;
        public readonly Item Worn;
        /// <summary>Swapped (or taken out); <see cref="Result"/> says how.</summary>
        public bool Done { get; private set; }
        public string Result { get; private set; }
        public string Failure { get; private set; }

        private readonly Item reactorItem;
        private readonly Reactor reactor;
        private readonly ItemContainer container;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;

        public AIObjectiveSwapRod(Character character, AIObjectiveManager manager, Item reactorItem, Reactor reactor, ItemContainer container, Item spare, Item worn)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.reactorItem = reactorItem;
            this.reactor = reactor;
            this.container = container;
            Spare = spare;
            Worn = worn;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason)
        {
            Failure = reason;
            Abandon = true;
        }

        public override void Act(float deltaTime)
        {
            if (Done || Failure != null) { return; }
            if (reactorItem.Removed || reactorItem.Condition <= 0f) { Fail("反應爐壞了"); return; }
            if (Spare != null)
            {
                if (Spare.Removed) { Fail("備用燃料棒不見了"); return; }
                if (container.Inventory.Contains(Spare)) { Fail("燃料棒已經有人放進去了"); return; }
                if (!Spare.IsOwnedBy(character))
                {
                    if (Spare.GetRootInventoryOwner() is Character) { Fail("備用燃料棒被別人拿走了"); return; }
                    TryAddSubObjective(ref getItem,
                        () => new AIObjectiveGetItem(character, Spare, objectiveManager, equip: false)
                        {
                            MustBeSpecificItem = true,
                            AllowStealing = false,
                            SpeakIfFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref getItem),
                        onAbandon: () => Fail("拿不到備用燃料棒"));
                    return;
                }
            }
            // Someone else changed the rods meanwhile: start over with a fresh look.
            if (Worn != null && !container.Inventory.Contains(Worn)) { Fail("燃料棒已經有人換過了"); return; }
            if (Worn == null && ReactorFuel.LiveRods(container).Any()) { Fail("已經有人放燃料棒了"); return; }
            if (!character.CanInteractWith(reactorItem, checkLinked: false))
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(reactorItem, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref goTo),
                    onAbandon: () => Fail("走不到反應爐"));
                return;
            }
            RemoveSubObjective(ref goTo);
            Swap();
        }

        private void Swap()
        {
            var inventory = container.Inventory;
            float before = ReactorFuel.Total(container);
            float temperature = reactor.Temperature;
            var spent = ReactorFuel.Rods(container).Where(i => i.Condition <= 0f && i != Worn).ToList();
            foreach (var rod in spent) { TakeOut(rod); }
            if (Spare == null)
            {
                // Overheating: everything that isn't needed for the load, in one go.
                var surplus = ReactorFuel.Surplus(container, ReactorFuel.NeededNow(reactor));
                if (surplus.Count == 0)
                {
                    Fail("已經沒有多的燃料棒");
                    return;
                }
                foreach (var rod in surplus) { TakeOut(rod); }
                Finish(before, temperature, $"拿出多的燃料棒 {string.Join("、", surplus.Select(r => $"{r.Name}（{r.ConditionPercentage:0}%）"))}", surplus.Concat(spent));
                return;
            }
            if (Worn != null && !TakeOut(Worn))
            {
                Fail($"{Worn.Name} 拿不出來");
                return;
            }
            if (!inventory.TryPutItem(Spare, character))
            {
                // Never leave the reactor without the rod it had.
                if (Worn != null) { inventory.TryPutItem(Worn, character); }
                Fail($"{Spare.Name} 放不進去");
                return;
            }
            Finish(before, temperature, $"換上 {Spare.Name}（{Spare.ConditionPercentage:0}%）" +
                (Worn != null ? $"，拿出 {Worn.Name}（{Worn.ConditionPercentage:0}%）" : "") + (spent.Count > 0 ? $"，清掉 {spent.Count} 根用完的" : ""),
                Worn != null ? spent.Append(Worn) : spent);
        }

        private void Finish(float before, float temperature, string what, IEnumerable<Item> takenOut)
        {
            if (character.AIController is HumanAIController ai)
            {
                foreach (var rod in takenOut.Where(r => !r.Removed).ToList()) { ai.StoreItem(rod); }
            }
            Result = $"{what}：燃料量 {before:0} → {ReactorFuel.Total(container):0}，換的時候溫度 {temperature:0}";
            Done = true;
            IsCompleted = true;
        }

        /// <summary>Into a pocket, else onto the floor (put away afterwards either way).</summary>
        private bool TakeOut(Item rod)
        {
            if (!character.Inventory.TryPutItem(rod, character, CharacterInventory.AnySlot)) { rod.Drop(character); }
            return !container.Inventory.Contains(rod);
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
        }
    }
}
