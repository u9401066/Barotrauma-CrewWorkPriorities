using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Repairs one device (a specialist taking over from a crewmate), at a fixed priority.</summary>
    internal sealed class AIObjectiveCrewRepair : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp crew repair".ToIdentifier();
        public override bool AllowInAnySub => true;

        private readonly Item target;
        private readonly float priority;
        private AIObjectiveRepairItem repair;
        private bool finished;

        public AIObjectiveCrewRepair(Character character, AIObjectiveManager objectiveManager, Item target, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            this.target = target;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!finished && (target == null || target.Removed || (!target.Repairables.Any(r => r.IsBelowRepairThreshold) && target.ConditionPercentage >= 99f && repair == null)))
            {
                finished = true;
                IsCompleted = true;
            }
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            TryAddSubObjective(ref repair,
                () => new AIObjectiveRepairItem(character, target, objectiveManager, 1f, isPriority: true),
                onCompleted: () => { finished = true; IsCompleted = true; },
                onAbandon: () => { finished = true; Abandon = true; });
        }

        public override void Reset()
        {
            base.Reset();
            repair = null;
        }
    }
}
