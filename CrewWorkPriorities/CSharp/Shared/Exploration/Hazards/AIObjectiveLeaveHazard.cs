using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Out of the reach of something aboard that irradiates (<see cref="Hazards.MustLeave"/>): to the nearest place clear of
    /// it (<see cref="Hazards.SafeSpot"/>), above the bot's work and below a player's orders, done as soon as it is out.
    /// The work that kept it there finds the hazard at its edge afterwards (<see cref="Hazards.HoldsBack"/>).
    /// </summary>
    internal sealed class AIObjectiveLeaveHazard : AIObjective
    {
        private const double PlanInterval = 2.0;

        public override Identifier Identifier { get; set; } = "cwp leave hazard".ToIdentifier();
        public override bool KeepDivingGearOn => true;
        public override bool IgnoreUnsafeHulls => true;

        private AIObjectiveGoTo goTo;
        private WayPoint spot;
        private double nextPlan;

        public AIObjectiveLeaveHazard(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>Above the automatic work, below orders (as going to the medic).</summary>
        internal static float LeavePriority => System.Math.Min(Config.TopPriority + 0.45f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        public override float GetPriority()
        {
            if (character.IsIncapacitated || !Hazards.MustLeave(character))
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            Priority = LeavePriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => !Hazards.MustLeave(character);

        public override void Act(float deltaTime)
        {
            double now = Timing.TotalTime;
            if (now >= nextPlan)
            {
                nextPlan = now + PlanInterval;
                var next = Hazards.SafeSpot(character);
                if (next != spot)
                {
                    spot = next;
                    RemoveSubObjective(ref goTo);
                }
            }
            if (spot == null) { return; }
            var target = spot;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 40f)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () => RemoveSubObjective(ref goTo));
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            spot = null;
        }
    }
}
