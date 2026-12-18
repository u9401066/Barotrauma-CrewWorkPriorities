using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Test only: walk to a room (or a spot: a waypoint), above everything else. 2.22.5: on <see cref="CwpGoHold"/> (held
    /// there until taken away: never released; no reset of its own, as before).
    /// </summary>
    internal sealed class AIObjectiveTestGo : CwpGoHold
    {
        public override Identifier Identifier { get; set; } = "cwp test go".ToIdentifier();
        private readonly ISpatialEntity to;
        private readonly float priority;

        public AIObjectiveTestGo(Character character, AIObjectiveManager manager, ISpatialEntity to, float priority = 0f) : base(character, manager, 1f)
        {
            this.to = to;
            // Just below orders unless told otherwise ("work": a priority among the bot's own tasks).
            this.priority = priority > 0f ? priority : AIObjectiveManager.LowestOrderPriority - 0.1f;
        }

        public override float GetPriority() => Priority = priority;

        /// <summary>The room or waypoint it walks to.</summary>
        protected override ISpatialEntity Spot() => to;

        public override void Act(float deltaTime) =>
            GoToward(() => new AIObjectiveGoTo(Spot(), character, objectiveManager, repeat: true, getDivingGearIfNeeded: false) { SpeakIfFails = false });
    }
}
