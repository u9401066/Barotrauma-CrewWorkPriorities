using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The walker on its upkeep round (<see cref="Upkeep"/>, Upkeep.Round.cs): walks to the room the round names, stands
    /// there a moment, then goes to the next one the round names. It only carries the round out: which rooms are left and
    /// what was found live in <see cref="Upkeep"/>, because vanilla throws a bot's objectives away whenever its orders
    /// change, and the round then gives it a new one. Its priority is &lt;Upkeep roundpriority&gt; while the round runs and
    /// 0 while it is held up, so everything more important comes first by vanilla's own ranking.
    /// </summary>
    internal sealed class AIObjectiveUpkeepRound : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp upkeep round".ToIdentifier();
        // Our own station is a friendly sub of the crew's team: the round walks its rooms too.
        public override bool AllowInFriendlySubs => true;

        private AIObjectiveGoTo goTo;
        private Hull target;

        public AIObjectiveUpkeepRound(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            if (!Upkeep.RoundHolds(character))
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            // Held up (a fight, an order), outside or in a sub that isn't ours: never abandoned (that rebuilds every objective).
            Priority = IsAllowed && Upkeep.RoundTarget(character) != null ? Upkeep.Settings.RoundPriority : 0f;
            return Priority;
        }

        public override bool CheckObjectiveState() => !Upkeep.RoundHolds(character);

        public override void Act(float deltaTime)
        {
            var next = Upkeep.RoundTarget(character);
            if (next != target)
            {
                target = next;
                RemoveSubObjective(ref goTo);
            }
            if (target == null) { return; }
            if (character.CurrentHull == target && !character.IsClimbing)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                Upkeep.RoundLook(character, target, deltaTime);
                return;
            }
            var room = target;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(room, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 100f)
                {
                    // Done only once inside: vanilla's go-to to a room ends close to its centre, which can be outside a tall room's floor.
                    requiredCondition = () => character.CurrentHull == room,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false
                },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    Upkeep.RoundUnreachable(character, room);
                });
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            target = null;
        }
    }
}
