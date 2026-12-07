using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The caregiver on its ward round (<see cref="Rounds"/>): walks up to the crewmate the round names, stands by them
    /// and looks for a few seconds, then goes to the next one the round names. It only carries the round out: whom to
    /// see, how long each look has lasted and what was found live in <see cref="Rounds"/>, because vanilla throws a
    /// bot's objectives away whenever its orders change, and the round then just gives it a new one. Its priority is
    /// <see cref="Rounds.Priority"/> while the round runs and 0 while the caregiver is busy, so first aid, standby,
    /// battle stations, damage control and every order come first by vanilla's own ranking.
    /// </summary>
    internal sealed class AIObjectiveRounds : AIObjective
    {
        private const float CloseEnough = 100f;

        public override Identifier Identifier { get; set; } = "cwp ward round".ToIdentifier();
        // The look goes on while the walk still runs (the patient shifts about), and a new target ends the old walk at once.
        public override bool ConcurrentObjectives => true;

        private AIObjectiveGoTo goTo;
        private Character target;

        public AIObjectiveRounds(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            if (!Rounds.Holds(character))
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            // Outside, or in a sub that isn't ours: held up, never abandoned (an abandoned objective makes vanilla rebuild all of them).
            Priority = IsAllowed && Rounds.TargetOf(character) != null ? Rounds.Priority : 0f;
            return Priority;
        }

        public override bool CheckObjectiveState() => !Rounds.Holds(character);

        public override void Act(float deltaTime)
        {
            var next = Rounds.TargetOf(character);
            if (next != target)
            {
                target = next;
                RemoveSubObjective(ref goTo);
            }
            if (target == null) { return; }
            if (Rounds.InReach(character, target))
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                HumanAIController.FaceTarget(target);
                Rounds.Look(character, target, deltaTime);
                return;
            }
            var patient = target;
            // The walk never ends by itself (requiredCondition): vanilla's go-to grabs a character it has reached for a
            // moment to test the reach, which takes them out of the hands of whoever is dragging them. It still gives up
            // on a way it can't or won't take.
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(patient, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
                {
                    requiredCondition = () => false,
                    SpeakIfFails = false,
                    DebugLogWhenFails = false
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    Rounds.Unreachable(character, patient);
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
