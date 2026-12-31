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
    /// (Ref R3: AIObjectiveMoveItem.cs) never sets RemoveEmpty, MustBeSpecificItem or AllowStealing=false, and drops the
    /// item on a failed contain (DropIfFails), so reusing it would not be behaviour-equal (SPEC M6 "switch: none").
    /// </summary>
    internal sealed class AIObjectiveStockMove : AIObjectiveMoveItem
    {
        public override Identifier Identifier { get; set; } = "cwp stock move".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;
        /// <summary>As before M6 (vanilla's MoveItem asks for one free hand in IsAllowed; this objective never did).</summary>
        public override bool RequireOneHandAvailable => false;
        /// <summary>
        /// 2.22.2 deep review 3: a salvage trip (<see cref="Away"/>) leaves our subs, so vanilla's IsAllowed must not abandon it
        /// in the water or aboard the enemy vessel (MoveItem allows neither); home trips keep vanilla's rule.
        /// </summary>
        public override bool AllowOutsideSubmarine => Away;
        public override bool AllowInAnySub => Away;
        public override bool KeepDivingGearOn => Away;

        public readonly Item Item;
        public readonly ItemContainer To;
        public Func<Item, bool> RemoveExisting;
        /// <summary>2.26.0: what <see cref="RemoveExisting"/> picks comes out even when the loader has another free slot (a good round put back).</summary>
        public bool MakeRoom;
        public Func<bool> Then;
        public string Failure;
        public Item FailedOn;
        /// <summary>
        /// Hotfix 2.22.6.1 (H2, &lt;CareFixes prepsafe&gt;, set by TablePrep): a failed trip keeps the item in the bot's pocket
        /// (tidying puts it away on the bot's own side) instead of dropping it wherever the bot stands (12-18: the surgical
        /// kit lay on the station's medbay floor for the rest of the stay).
        /// </summary>
        public bool KeepOnFail;
        /// <summary>
        /// 2.22.2 deep review 3 (WreckSalvage): the item is on another vessel. The walk there and the walk back are vanilla
        /// GoTos allowed outside (vanilla's GetItem abandons in the water and ContainItem's walk never goes outside), and an
        /// item on a dead non-crew body may be taken (vanilla's GetItem searches bodies).
        /// </summary>
        public bool Away;
        /// <summary>
        /// 2.22.2 deep review 4 (WreckSalvage): the bot can still take the item without dropping anything, asked again right
        /// before the pickup (the walk there may have put on diving gear and pushed a helmet or armour into a pocket). Null: not asked.
        /// </summary>
        public Func<Item, bool> CanTake;
        private AIObjectiveGetItem getItem;
        private AIObjectiveContainItem contain;
        private AIObjectiveCleanupItem stow;
        private AIObjectiveGoTo goTo;
        private AIObjectiveGoTo reach;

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
            // 2.22.2 deep review 4: a salvage trip that fails off our subs keeps the item (as an aborted or stalled trip does);
            // dropped there it would sink or stay behind. The bot is called home with it.
            if (Away && !WorldState.IsCrewSub(character.Submarine)) { return; }
            if (KeepOnFail) { return; }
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
            if (To != null && !Storage.MayStoreOnCargo(To.Item, Item))
            {
                KeepOnFail = true;
                Fail($"放不進 {To.Item.Name}", To.Item);
                return;
            }
            if (Item.GetRootInventoryOwner() is Character other && other != character && !(Away && other.IsDead && !Sides.IsCrew(other)))
            {
                Fail($"{Item.Name} 被別人拿走了", Item);
                return;
            }
            if (!Item.IsOwnedBy(character))
            {
                // Salvage: first over to the item's vessel (GetItem only walks inside the sub the bot is on).
                var root = Item.GetRootInventoryOwner();
                var there = (root as Character)?.Submarine ?? Item.Submarine;
                if (Away && there != null && character.Submarine != there)
                {
                    // 2.22.2 deep review 4: done only inside that vessel (vanilla's GoTo completes next to the item from the
                    // water at a breach, and its GetItem abandons outside), so the walk goes on in through the gap.
                    TryAddSubObjective(ref reach,
                        () => new AIObjectiveGoTo((ISpatialEntity)root ?? Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true)
                        {
                            AllowGoingOutside = true,
                            SpeakIfFails = false,
                            requiredCondition = () => character.Submarine == there
                        },
                        onCompleted: () => RemoveSubObjective(ref reach),
                        onAbandon: () => Fail($"走不到 {Item.Name}", Item));
                    return;
                }
                if (getItem == null && CanTake != null && !CanTake(Item)) { Fail($"身上放不下 {Item.Name}", Item); return; }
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
            if (To != null && Away && !WorldState.IsCrewSub(character.Submarine) && !character.CanInteractWith(To.Item, checkLinked: false))
            {
                // Salvage: back to our sub first (ContainItem's own walk never goes outside).
                TryAddSubObjective(ref reach,
                    () => new AIObjectiveGoTo(To.Item, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true) { AllowGoingOutside = true, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref reach),
                    onAbandon: () => Fail($"走不到 {To.Item.Name}", To.Item));
                return;
            }
            if (To != null)
            {
                bool loader = RemoveExisting != null;
                TryAddSubObjective(ref contain,
                    () => new AIObjectiveContainItem(character, Item, To, objectiveManager)
                    {
                        RemoveEmpty = loader,
                        RemoveExisting = MakeRoom,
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
                // 2.26.0: no place for it is no success (it was dropped, and the keeper's log said "done").
                onAbandon: () => Fail($"沒有地方放 {Item.Name}", Item));
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            contain = null;
            stow = null;
            goTo = null;
            reach = null;
        }
    }
}
