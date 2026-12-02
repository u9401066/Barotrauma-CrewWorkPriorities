using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Goes to a character or an item (inside or out in the water) and does something once there: pick it up, hand over
    /// a tank. Vanilla's get-item gives up as soon as the bot is outside the sub, so the escort's errands use this.
    /// </summary>
    internal sealed class AIObjectiveEscortReach : AIObjective
    {
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.0;

        public override Identifier Identifier { get; set; } = "cwp escort reach".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly ISpatialEntity Target;
        /// <summary>Along the level's waypoints instead of straight (rock in the way).</summary>
        public bool PathOutside;
        private readonly Func<bool> reached;
        private readonly Func<bool> act;
        private readonly float timeout;
        private readonly float closeEnough;
        private AIObjectiveGoTo goTo;
        private float elapsed;
        private int failures;
        private double nextGoTo;
        private bool finished;

        public AIObjectiveEscortReach(Character character, AIObjectiveManager objectiveManager, ISpatialEntity target, Func<bool> reached, Func<bool> act,
            float timeout, float closeEnough = 0f)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Target = target;
            this.reached = reached;
            this.act = act;
            this.timeout = timeout;
            this.closeEnough = closeEnough;
        }

        public override float GetPriority()
        {
            Priority = finished ? 0f : AIObjectiveManager.LowestOrderPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            elapsed += deltaTime;
            if (elapsed > timeout || Target == null || (Target is Entity entity && entity.Removed))
            {
                Finish(false);
                return;
            }
            if (reached())
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                Finish(act());
                return;
            }
            if (Timing.TotalTime < nextGoTo) { return; }
            // Out in open water a straight swim beats the level's waypoint graph; into a wreck it needs the path.
            bool open = character.CurrentHull == null && AIObjectiveGoTo.GetTargetHull(Target) == null;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(Target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: closeEnough)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    UsePathingOutside = !open || PathOutside
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++failures >= MaxGoToFailures) { Finish(false); }
                });
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            if (success) { IsCompleted = true; }
            else { Abandon = true; }
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
