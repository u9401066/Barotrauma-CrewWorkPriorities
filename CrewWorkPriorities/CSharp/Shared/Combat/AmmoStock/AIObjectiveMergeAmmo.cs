using Barotrauma;
using Barotrauma.Items.Components;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Takes a leftover box to another box of the same kind (in a turret loader, on a shelf or on the floor), pours it
    /// in (vanilla's combine: the target gains what fits, the leftover keeps the rest), then puts the leftover back
    /// where it came from (an empty one too: it waits there for recycling).
    /// </summary>
    internal sealed class AIObjectiveMergeAmmo : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp merge ammo".ToIdentifier();
        public override bool AllowAutomaticItemUnequipping => false;

        public readonly Item Source;
        public readonly Item Target;
        private readonly ItemContainer home;
        public string Failure;
        /// <summary>What the failure was about (cooled down for a while); null: nothing to hold against anything.</summary>
        public Item FailedOn;
        /// <summary>% of a full box moved into the target.</summary>
        public float Moved;
        private bool merged;
        private int approaches;
        private AIObjectiveGetItem getItem;
        private AIObjectiveGoTo goTo;
        private AIObjectiveContainItem putBack;
        private AIObjectiveCleanupItem stow;

        public AIObjectiveMergeAmmo(Character character, AIObjectiveManager objectiveManager, Item source, Item target)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Source = source;
            Target = target;
            home = (source.ParentInventory as ItemInventory)?.Container;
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
            if (!Source.Removed && Source.IsOwnedBy(character)) { Source.Drop(character); }
        }

        public override void Act(float deltaTime)
        {
            if (!merged)
            {
                if (Source.Removed || Target.Removed) { Fail("彈藥箱不見了", null); return; }
                if (Target.GetRootInventoryOwner() is Character t && t != character) { Fail($"{Target.Name} 被別人拿走了", Target); return; }
                if (Source.GetRootInventoryOwner() is Character s && s != character) { Fail($"{Source.Name} 被別人拿走了", Source); return; }
                // Filled or emptied meanwhile (vanilla cleanup, a gunner): nothing to do, nothing to hold against anyone.
                if (Source.Condition <= 0f || Target.IsFullCondition)
                {
                    Fail("不用合了（已經滿了或空了）", null);
                    return;
                }
                if (!Source.IsOwnedBy(character))
                {
                    TryAddSubObjective(ref getItem,
                        () => new AIObjectiveGetItem(character, Source, objectiveManager, equip: false)
                        {
                            MustBeSpecificItem = true,
                            AllowStealing = false,
                            SpeakIfFails = false
                        },
                        onCompleted: () => RemoveSubObjective(ref getItem),
                        onAbandon: () => Fail($"拿不到 {Source.Name}", Source));
                    return;
                }
                var station = Target.RootContainer ?? Target;
                if (!character.CanInteractWith(station, checkLinked: false))
                {
                    TryAddSubObjective(ref goTo,
                        () =>
                        {
                            approaches++;
                            return new AIObjectiveGoTo(station, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                            {
                                SpeakIfFails = false
                            };
                        },
                        onCompleted: () => RemoveSubObjective(ref goTo),
                        onAbandon: () => Fail($"走不到 {station.Name}", station));
                    if (approaches > MaxApproaches) { Fail($"搆不到 {station.Name}", station); }
                    return;
                }
                RemoveSubObjective(ref goTo);
                float before = Target.Condition;
                if (!Target.Combine(Source, character))
                {
                    Fail("合不起來", Target);
                    return;
                }
                Moved = (Target.Condition - before) / Math.Max(Target.MaxCondition, 0.01f) * 100f;
                merged = true;
                return;
            }
            // The leftover goes back where it came from; with nothing to go back to, wherever vanilla puts boxes.
            if (Source.Removed || !Source.IsOwnedBy(character))
            {
                IsCompleted = true;
                return;
            }
            if (home != null && !home.Item.Removed && home.Inventory.CanBePut(Source))
            {
                TryAddSubObjective(ref putBack, () => new AIObjectiveContainItem(character, Source, home, objectiveManager) { RemoveEmpty = false },
                    onCompleted: () => IsCompleted = true,
                    onAbandon: () =>
                    {
                        Source.Drop(character);
                        IsCompleted = true;
                    });
                return;
            }
            if (Source.Condition > 0f)
            {
                // To where storage puts it (2.20.7: the one answer of every put-away path), vanilla's own search if none.
                TryAddSubObjective(ref stow, () => new AIObjectiveCleanupItem(Source, character, objectiveManager) { PreferredContainer = Storage.HomeFor(Source, character) },
                    onCompleted: () => IsCompleted = true,
                    onAbandon: () =>
                    {
                        if (Source.IsOwnedBy(character)) { Source.Drop(character); }
                        IsCompleted = true;
                    });
                return;
            }
            Source.Drop(character);
            IsCompleted = true;
        }

        public override void Reset()
        {
            base.Reset();
            getItem = null;
            goTo = null;
            putBack = null;
            stow = null;
        }
    }
}
