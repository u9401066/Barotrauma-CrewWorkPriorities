using Barotrauma;
using Barotrauma.Items.Components;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Refills carried gear using an actual spare. Vanilla containment searches the entire personal inventory,
    /// including units in use, and passes a percentage to a fetch that tests raw condition. A regular fetch with
    /// a percentage filter, then the existing one-frame exchange, keeps the old unit if the new one cannot go in.
    /// </summary>
    internal sealed class AIObjectiveToolFill : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp refill".ToIdentifier();
        private readonly ItemContainer target;
        private readonly GearEntry entry;
        private readonly float minimum, priority;
        private AIObjectiveGetItem fetch;
        private bool done;
        private int attempts;

        /// <summary>A null entry means the tank of diving gear currently worn by this character.</summary>
        internal AIObjectiveToolFill(Character bot, AIObjectiveManager manager, ItemContainer target, GearEntry entry, float minimum, float priority)
            : base(bot, manager, 1f)
        {
            this.target = target;
            this.entry = entry;
            this.minimum = minimum;
            this.priority = priority;
        }

        public override float GetPriority() => Priority = done || Abandon ? 0f : priority;
        public override bool CheckObjectiveState() => done;

        private bool StillHeld() => WorldState.HasHands(character, both: false) && !target.Item.Removed && target.Item.GetRootInventoryOwner() == character &&
            target.Item.HasAccess(character) && !Armory.IsLocked(target.Item, character) && !target.Inventory.Locked &&
            (entry == null ? character.HasEquippedItem(target.Item) : !BulkHaul.Claims(target.Item) && !Surgery.Keeps(target.Item));

        private bool Available(Item item) => Loadout.CanFetchFill(character, item, target, entry, minimum);

        public override void Act(float deltaTime)
        {
            if (done || Abandon) { return; }
            if (!StillHeld()) { Abandon = true; return; }
            int? slot = entry == null ? DivingGear.OxygenSlot(target) : null;
            bool InSlot(Item unit) => !slot.HasValue || target.Inventory.IsInSlot(unit, slot.Value);
            if (entry == null ? target.Inventory.AllItems.Any(i => InSlot(i) && i.HasTag(Tags.OxygenSource) && i.ConditionPercentage >= minimum)
                : !Loadout.NeedsFill(entry, target.Item, out _)) { done = true; return; }
            var fresh = Loadout.CarriedFill(character, target, entry, minimum);
            if (fresh == null)
            {
                if (fetch != null) { return; }
                if (++attempts > 2) { Abandon = true; return; }
                var ids = entry?.Fill ?? new[] { Tags.OxygenSource };
                TryAddSubObjective(ref fetch, () => new AIObjectiveGetItem(character, ids, objectiveManager, equip: false, checkInventory: false)
                {
                    ItemFilter = Available,
                    TargetCondition = 0f,
                    AllowStealing = false,
                    SpeakIfFails = false,
                    AllowToFindDivingGear = false,
                    AllowDangerousPressure = entry == null,
                    AbortCondition = _ => !StillHeld() || (fetch?.TargetItem is Item chosen && !chosen.IsOwnedBy(character) && !Available(chosen))
                }, onCompleted: () => RemoveSubObjective(ref fetch), onAbandon: () => Abandon = true);
                return;
            }

            // Never evict something unrelated from a multi-purpose tool. A wrong tank must leave even if a second slot is free.
            var old = target.Inventory.AllItems.FirstOrDefault(i => InSlot(i) && Loadout.WrongTank(target.Item, i));
            if (old == null && !(slot.HasValue ? target.Inventory.CanBePutInSlot(fresh, slot.Value) : target.Inventory.CanBePut(fresh)))
            {
                old = target.Inventory.AllItems.FirstOrDefault(i =>
                    InSlot(i) && (entry == null ? i.HasTag(Tags.OxygenSource) && i.ConditionPercentage < minimum : entry.IsFill(i) && i.ConditionPercentage <= entry.FillMin) &&
                    target.CanBeContained(fresh, target.Inventory.FindIndex(i)));
                if (old == null) { Abandon = true; return; }
            }
            if (AIObjectiveSwap.Exchange(character, target.Inventory, fresh, old, mayDrop: entry == null, slot: slot) != null)
            {
                Abandon = true;
                return;
            }
            done = true;
        }

        public override void Reset()
        {
            base.Reset();
            fetch = null;
        }
    }
}
