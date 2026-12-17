using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fetches one specific item and puts it into a container (a turret loader, a shelf, the deconstructor), or with
    /// no container wherever vanilla cleanup would; <see cref="RemoveExisting"/> picks the spent box it replaces and
    /// <see cref="Then"/> runs once the item is in (starting the deconstructor).
    /// 2.22.2 (K4, SPEC M6): a vanilla AIObjectiveMoveItem by type (vanilla's item and container are the base's), so the crew
    /// list, CwpOwned and every "is it moving an item" test see what it is. Its own Act stays: vanilla's MoveItem Act
    /// (Ref R17: AIObjectiveMoveItem.cs) never sets RemoveEmpty, MustBeSpecificItem or AllowStealing=false, and drops the
    /// item on a failed contain (DropIfFails), so reusing it would not be behaviour-equal (SPEC M6 "switch: none").
    /// </summary>
    internal sealed class AIObjectiveStockMove : AIObjectiveMoveItem
    {
        public override Identifier Identifier { get; set; } = "cwp stock move".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>As before M6 (vanilla's MoveItem asks for one free hand in IsAllowed; this objective never did).</summary>
        public override bool RequireOneHandAvailable => false;

        public readonly Item Item;
        public readonly ItemContainer To;
        public Func<Item, bool> RemoveExisting;
        public Func<bool> Then;
        public string Failure;
        public Item FailedOn;
        private AIObjectiveGetItem getItem;
        private AIObjectiveContainItem contain;
        private AIObjectiveCleanupItem stow;
        private AIObjectiveGoTo goTo;

        public AIObjectiveStockMove(Character character, AIObjectiveManager objectiveManager, Item item, ItemContainer to)
            : base(character, item, objectiveManager, null, to, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            DropIfFails = false;
            Item = item;
            To = to;
        }

        public override float GetPriority()
        {
            if (!IsAllowed) { HandleDisallowed(); }
            return Priority;
        }

        public override bool CheckObjectiveState() => IsCompleted;

        private void Fail(string reason, Item on)
        {
            Failure = reason;
            FailedOn = on;
            Abandon = true;
            if (!Item.Removed && Item.IsOwnedBy(character)) { Item.Drop(character); }
        }

        public override void Act(float deltaTime)
        {
            if (Item.Removed) { Fail($"{Item.Name} 不見了", null); return; }
            if (To != null && (To.Item.Removed || To.Item.Condition <= 0f)) { Fail($"{To.Item.Name} 壞了或不見了", To.Item); return; }
            if (To != null && To.Inventory.Contains(Item))
            {
                if (Then == null)
                {
                    IsCompleted = true;
                    return;
                }
                if (!character.CanInteractWith(To.Item, checkLinked: false))
                {
                    TryAddSubObjective(ref goTo,
                        () => new AIObjectiveGoTo(To.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f) { SpeakIfFails = false },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => Fail($"走不到 {To.Item.Name}", To.Item));
                    return;
                }
                if (Then()) { IsCompleted = true; }
                else { Fail($"{To.Item.Name} 啟動不了（沒電？）", To.Item); }
                return;
            }
            if (Item.GetRootInventoryOwner() is Character other && other != character) { Fail($"{Item.Name} 被別人拿走了", Item); return; }
            if (!Item.IsOwnedBy(character))
            {
                TryAddSubObjective(ref getItem,
                    () => new AIObjectiveGetItem(character, Item, objectiveManager, equip: false)
                    {
                        MustBeSpecificItem = true,
                        AllowStealing = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () => RemoveSubObjective(ref getItem),
                    onAbandon: () => Fail($"拿不到 {Item.Name}", Item));
                return;
            }
            if (To != null)
            {
                bool loader = RemoveExisting != null;
                TryAddSubObjective(ref contain,
                    () => new AIObjectiveContainItem(character, Item, To, objectiveManager)
                    {
                        RemoveEmpty = loader,
                        RemoveExistingWhenNecessary = loader,
                        RemoveExistingPredicate = RemoveExisting,
                        RemoveMax = loader ? 1 : null
                    },
                    onCompleted: () => RemoveSubObjective(ref contain),
                    onAbandon: () => Fail($"放不進 {To.Item.Name}", To.Item));
                return;
            }
            // To where storage puts it (2.20.7: the one answer of every put-away path), vanilla's own search if none.
            TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(Item, character, objectiveManager) { PreferredContainer = Storage.HomeFor(Item, character) },
                onCompleted: () => IsCompleted = true,
                onAbandon: () =>
                {
                    if (Item.IsOwnedBy(character)) { Item.Drop(character); }
                    IsCompleted = true;
                });
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            contain = null;
            stow = null;
            goTo = null;
        }
    }
}
