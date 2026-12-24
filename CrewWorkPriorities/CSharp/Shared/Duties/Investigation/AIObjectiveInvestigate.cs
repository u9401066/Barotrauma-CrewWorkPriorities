using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Goes to where a clue came from and looks around (seeing is <see cref="Awareness"/>'s, once a second). Smoke is
    /// followed from room to room towards where it is thicker, a few rooms at most. Done when the cause is seen, when
    /// someone else found it first, or with nothing found (<see cref="Outcome"/> says which).
    /// </summary>
    internal sealed class AIObjectiveInvestigate : AIObjective
    {
        /// <summary>Rooms followed along the smoke after the first one.</summary>
        private const int MaxSteps = 4;
        /// <summary>Time to look around once there: perception runs once a second.</summary>
        private const float LookTime = 1.5f;

        public override Identifier Identifier { get; set; } = "cwp investigate".ToIdentifier();

        public readonly Awareness.Clue Clue;
        /// <summary>What came of it (null: still going); "看到了：…" when the cause was seen.</summary>
        public string Outcome { get; private set; }
        public bool Found { get; private set; }
        /// <summary>Got there and looked (false: couldn't get there).</summary>
        public bool Looked { get; private set; }
        public Hull Target => target;
        private readonly float priority;
        private Hull target;
        private int steps;
        private float looked;
        private bool arrived;
        private AIObjectiveGoTo goTo;

        public AIObjectiveInvestigate(Character character, AIObjectiveManager manager, Awareness.Clue clue, float priority)
            : base(character, manager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Clue = clue;
            target = Upkeep.Lookout(clue.Hull) ?? clue.Hull;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            if (Clue.Resolved || Outcome != null)
            {
                IsCompleted = true;
                Priority = 0f;
            }
            else { Priority = Config.Enabled ? priority : 0f; }
            return Priority;
        }

        public override bool CheckObjectiveState() => Clue.Resolved || Outcome != null;

        public override void Act(float deltaTime)
        {
            if (target == null || target.Removed)
            {
                Finish("不知道該去哪裡看");
                return;
            }
            if (!arrived && character.CurrentHull != target)
            {
                TryAddSubObjective(ref goTo,
                    () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true) { SpeakIfFails = false },
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref goTo);
                        arrived = true;
                    },
                    onAbandon: () => Finish($"去不了{Awareness.RoomName(target)}"));
                return;
            }
            arrived = true;
            looked += deltaTime;
            if (looked < LookTime) { return; }
            if (Awareness.FoundNear(character, target, Clue) is string seen)
            {
                Found = Looked = true;
                Finish($"看到了：{seen}");
                return;
            }
            if (Clue.Kind == Awareness.ClueKind.Smoke && steps < MaxSteps && Upkeep.Lookout(Senses.Upwind(target)) is Hull thicker && thicker != target)
            {
                steps++;
                target = thicker;
                looked = 0f;
                arrived = false;
                RemoveSubObjective(ref goTo);
                return;
            }
            Looked = true;
            Finish(Clue.Kind == Awareness.ClueKind.Smoke ? "沒看到火，煙可能是從別處飄過來的" : "看過了，沒看到異狀");
        }

        private void Finish(string outcome)
        {
            Outcome ??= outcome;
            IsCompleted = true;
        }
    }
}
