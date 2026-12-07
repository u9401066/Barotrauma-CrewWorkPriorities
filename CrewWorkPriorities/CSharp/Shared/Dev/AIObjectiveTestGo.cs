using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Test only: walk to a room (or a spot: a waypoint), above everything else.</summary>
    internal sealed class AIObjectiveTestGo : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp test go".ToIdentifier();
        private readonly ISpatialEntity to;
        private readonly float priority;
        private AIObjectiveGoTo goTo;

        public AIObjectiveTestGo(Character character, AIObjectiveManager manager, ISpatialEntity to, float priority = 0f) : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.to = to;
            // Just below orders unless told otherwise ("work": a priority among the bot's own tasks).
            this.priority = priority > 0f ? priority : AIObjectiveManager.LowestOrderPriority - 0.1f;
        }

        public override float GetPriority() => Priority = priority;

        public override bool CheckObjectiveState() => false;

        public override void Act(float deltaTime) =>
            TryAddSubObjective(ref goTo, () => new AIObjectiveGoTo(to, character, objectiveManager, repeat: true, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                onAbandon: () => RemoveSubObjective(ref goTo));
    }
}
