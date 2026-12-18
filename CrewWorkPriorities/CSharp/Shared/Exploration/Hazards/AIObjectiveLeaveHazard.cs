using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Out of the reach of something aboard that irradiates (<see cref="Hazards.MustLeave"/>): to the nearest place clear of
    /// it (<see cref="Hazards.SafeSpot"/>), above the bot's work and below a player's orders, done as soon as it is out.
    /// The work that kept it there finds the hazard at its edge afterwards (<see cref="Hazards.HoldsBack"/>). 2.22.5: one of
    /// the retreats on <see cref="CwpRetreat"/> (the go-to and the diving gear kept on are the base's).
    /// </summary>
    internal sealed class AIObjectiveLeaveHazard : CwpRetreat
    {
        private const double PlanInterval = 2.0;

        public override Identifier Identifier { get; set; } = "cwp leave hazard".ToIdentifier();
        public override bool IgnoreUnsafeHulls => true;

        private WayPoint spot;
        private double nextPlan;

        public AIObjectiveLeaveHazard(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
        }

        /// <summary>Above the automatic work, below orders (as going to the medic).</summary>
        internal static float LeavePriority => System.Math.Min(Config.TopPriority + 0.45f, AIObjectiveManager.LowestOrderPriority - 0.2f);

        /// <summary>Arrived within 40 px of the spot.</summary>
        protected override float CloseEnough => 40f;

        /// <summary>Vanilla's debug line when the go-to fails is off.</summary>
        protected override bool LogFails => false;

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

        /// <summary>The nearest spot clear of the hazard (null: none found).</summary>
        protected override ISpatialEntity Destination() => spot;

        public override void Act(float deltaTime)
        {
            double now = Timing.TotalTime;
            if (now >= nextPlan)
            {
                nextPlan = now + PlanInterval;
                var previous = spot;
                spot = Hazards.SafeSpot(character);
                Follow(previous);
            }
            if (spot == null) { return; }
            GoToward(spot);
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            spot = null;
        }
    }
}
