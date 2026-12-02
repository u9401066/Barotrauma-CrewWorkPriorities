using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Walks to the item (or the cabinet holding it) and changes into it.</summary>
    internal sealed class AIObjectiveChangeClothes : AIObjective
    {
        private const int MaxApproaches = 3;

        public override Identifier Identifier { get; set; } = "cwp change clothes".ToIdentifier();
        // Act every frame while walking: change as soon as the cabinet is within reach.
        public override bool ConcurrentObjectives => true;

        public readonly Item Target;
        public readonly InvSlotType Slot;
        public Item Old;
        public string Failure;
        private AIObjectiveGoTo goTo;
        private int approaches;

        public AIObjectiveChangeClothes(Character character, AIObjectiveManager objectiveManager, Item target, InvSlotType slot)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            Slot = slot;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            return Priority;
        }

        public override bool CheckObjectiveState() => character.Inventory?.GetItemInLimbSlot(Slot) == Target;

        public override void Act(float deltaTime)
        {
            if (Target.Removed || Target.Condition <= 0f || !Loadout.IsRestockSource(Target, character))
            {
                Failure = "已經不在了";
                Abandon = true;
                return;
            }
            var reach = Target.GetRootInventoryOwner() as Item ?? Target;
            if (Target.GetRootInventoryOwner() == character || character.CanInteractWith(reach, checkLinked: false))
            {
                RemoveSubObjective(ref goTo);
                Failure = Outfit.PutOn(character, Target, Slot, out Old);
                if (Failure == null) { IsCompleted = true; }
                else { Abandon = true; }
                return;
            }
            TryAddSubObjective(ref goTo,
                () =>
                {
                    approaches++;
                    return new AIObjectiveGoTo(reach, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 50f)
                    {
                        SpeakIfFails = false
                    };
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    Failure = "走不到";
                    Abandon = true;
                });
            if (approaches > MaxApproaches)
            {
                Failure = "搆不到";
                Abandon = true;
            }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
