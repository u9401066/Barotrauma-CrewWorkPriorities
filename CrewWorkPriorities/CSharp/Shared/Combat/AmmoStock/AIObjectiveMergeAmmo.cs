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
        private AIObjectiveStockMove putBack;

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
                // 2.22.2 (K4, ADDENDUM §11.3): through the item-removal ledger (vanilla's item combine; an emptied source is removed).
                if (!ItemLedger.Combine(Target, Source, character, "彈藥：合併半箱"))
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
            // 2.22.2 (K4, SPEC M6): one StockMove puts it back (its container if it still fits, else where storage puts it).
            bool reserved = home != null && !Storage.MayStoreOnCargo(home.Item, Source);
            bool back = !reserved && home != null && !home.Item.Removed && home.Inventory.CanBePut(Source);
            if (putBack != null || back || reserved || Source.Condition > 0f)
            {
                var destination = back ? home : reserved ? Storage.HomeFor(Source, character) : null;
                if (reserved && destination == null) { IsCompleted = true; return; }
                TryAddSubObjective(ref putBack, () => new AIObjectiveStockMove(character, objectiveManager, Source, destination) { KeepOnFail = reserved },
                    onCompleted: () => IsCompleted = true,
                    onAbandon: () =>
                    {
                        if (!reserved && putBack?.KeepOnFail != true && Source.IsOwnedBy(character)) { Source.Drop(character); }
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
        }
    }
}
