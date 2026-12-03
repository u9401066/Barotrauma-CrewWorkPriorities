using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Test only: walk to a room (or a spot: a waypoint), above everything else.</summary>
    internal sealed class AIObjectiveTestGo : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp test go".ToIdentifier();
        private readonly ISpatialEntity to;
        private AIObjectiveGoTo goTo;

        public AIObjectiveTestGo(Character character, AIObjectiveManager manager, ISpatialEntity to) : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.to = to;
        }

        public override float GetPriority() => Priority = AIObjectiveManager.LowestOrderPriority - 0.1f;

        public override bool CheckObjectiveState() => false;

        public override void Act(float deltaTime) =>
            TryAddSubObjective(ref goTo, () => new AIObjectiveGoTo(to, character, objectiveManager, repeat: true, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                onAbandon: () => RemoveSubObjective(ref goTo));
    }
}
