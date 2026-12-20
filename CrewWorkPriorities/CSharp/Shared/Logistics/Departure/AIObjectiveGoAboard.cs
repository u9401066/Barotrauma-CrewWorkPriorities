using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The departure recall's walk from our station to the sub (2.20.6, <see cref="Departure"/>): to the sub's room by the
    /// dock, until the bot is aboard or the recall is over. Above the profile's work while the recall runs; once a
    /// life-critical station job has had its time it also goes ahead of the fire team (<see cref="Departure.RecallPriority"/>).
    /// </summary>
    internal sealed class AIObjectiveGoAboard : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp go aboard".ToIdentifier();
        public override bool AllowInFriendlySubs => true;
        /// <summary>
        /// 2.22.10 audit (departure-2): allowed in any sub, as AIObjectiveComeAboard: an abandoned outpost's TeamID is None and
        /// fails vanilla's other branches (AIObjective.IsAllowed), which abandoned the walk at once; the goal is always the crew's own sub.
        /// </summary>
        public override bool AllowInAnySub => true;

        private AIObjectiveGoTo goTo;
        private readonly Hull room;

        /// <summary>Why it couldn't get there (null: it didn't fail).</summary>
        public string Failure { get; private set; }

        public AIObjectiveGoAboard(Character character, AIObjectiveManager objectiveManager, Hull room) : base(character, objectiveManager, 1f)
        {
            this.room = room;
        }

        private bool Aboard => WorldState.IsAboard(character, Submarine.MainSub);

        /// <summary>The recall's priority while it runs and the bot isn't aboard yet; 0 otherwise.</summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = Departure.Recalling && !Aboard ? Departure.RecallPriority(character) : 0f;
            return Priority;
        }

        public override bool CheckObjectiveState() => character.IsDead || Aboard || !Departure.Recalling;

        public override void Act(float deltaTime)
        {
            if (room == null || room.Removed)
            {
                Failure = "找不到船上的房間";
                Abandon = true;
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(room, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: 150f)
                {
                    SpeakIfFails = false,
                    DebugLogWhenFails = false,
                    requiredCondition = () => Aboard
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    Failure = "走不到船上";
                    Abandon = true;
                });
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
        }
    }
}
