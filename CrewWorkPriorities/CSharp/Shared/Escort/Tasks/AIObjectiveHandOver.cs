using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Fetches a specific item (a weapon out of a locked cabinet) and puts it into a crewmate's inventory.</summary>
    internal sealed class AIObjectiveHandOver : AIObjective
    {
        private const float HandRange = 130f;

        public override Identifier Identifier { get; set; } = "cwp hand over".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Item Item;
        public readonly Character Recipient;
        public bool Done { get; private set; }
        private readonly float priority;
        private AIObjectiveGetItem get;
        private AIObjectiveEscortReach reach;

        public AIObjectiveHandOver(Character character, AIObjectiveManager objectiveManager, Item item, Character recipient, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Item = item;
            Recipient = recipient;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!Done && (Item == null || Item.Removed || Recipient == null || Recipient.Removed || Recipient.IsDead))
            {
                Done = true;
                Abandon = true;
            }
            Priority = Done ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Done && !Abandon;

        public override void Act(float deltaTime)
        {
            if (Done) { return; }
            if (Item.GetRootInventoryOwner() == Recipient)
            {
                Finish(true);
                return;
            }
            if (Item.GetRootInventoryOwner() != character)
            {
                RemoveSubObjective(ref reach);
                TryAddSubObjective(ref get,
                    () => new AIObjectiveGetItem(character, Item, objectiveManager, equip: false) { MustBeSpecificItem = true, AllowStealing = false, SpeakIfFails = false },
                    onCompleted: () => RemoveSubObjective(ref get),
                    onAbandon: () => Finish(false));
                return;
            }
            RemoveSubObjective(ref get);
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, Recipient,
                    () => Vector2.DistanceSquared(character.WorldPosition, Recipient.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(Recipient),
                    () => Recipient.Inventory != null &&
                        (Recipient.Inventory.TryPutItem(Item, character, CharacterInventory.AnySlot) || Recipient.Inventory.TryPutItem(Item, character, Item.AllowedSlots)),
                    45f, HandRange * 0.6f),
                onCompleted: () => Finish(true),
                onAbandon: () => Finish(false));
        }

        private void Finish(bool success)
        {
            if (Done) { return; }
            Done = true;
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            get = null;
            reach = null;
        }
    }
}
