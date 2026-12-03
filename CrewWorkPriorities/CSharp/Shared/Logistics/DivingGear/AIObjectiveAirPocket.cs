using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// No diving suit can be had before the water crushes the bot (<see cref="SuitRun"/>): it goes to the room the suit run
    /// picked, one that stays survivable longest (or the nearest out of a room about to crush it), through rooms that don't
    /// crush it on the way, and waits there until a suit is in time again (a crewmate frees one, the breaches are sealed),
    /// it has one on, or the flood is over. Vanilla's finding safety waits meanwhile: inside the sub it only fetches diving
    /// gear, with no regard for pressure, and walked three bots into crushing rooms (live run 128); a room that isn't
    /// full has no pressure at all (Hull.cs). Vanilla's go-to would refuse the way through wet rooms for a bot without
    /// orders (its unsafe-room rule), so this ignores it, as the way out of the flames does, but not with intruders
    /// aboard (the rule also keeps bots out of their rooms, which the run's way doesn't know of on vanilla's path).
    /// The room is one vanilla's go-to walks into without fetching diving gear (SuitRun.Shelters).
    /// </summary>
    internal sealed class AIObjectiveAirPocket : AIObjective
    {
        public override Identifier Identifier { get; set; } = "cwp air pocket".ToIdentifier();
        public override bool ForceRun => true;
        public override bool KeepDivingGearOn => true;
        public override bool AllowInFriendlySubs => true;
        public override bool IgnoreUnsafeHulls => !WorldState.Boarded;

        private AIObjectiveGoTo goTo;
        private Hull room;

        public AIObjectiveAirPocket(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        /// <summary>
        /// Just above CWP's suit trip (59.6; a trip still in the list gives up at once), or above the way out of the flames
        /// when its room is about to crush it (SuitRun.EscapePriority); 0 while the wait doesn't run (an order, drowning,
        /// fire: SuitRun.Waits, vanilla's finding safety goes on then).
        /// </summary>
        public override float GetPriority()
        {
            if (!IsAllowed)
            {
                HandleDisallowed();
                return Priority;
            }
            Priority = SuitRun.Waits(character) ? SuitRun.RunPriority(character) + 0.05f : 0f;
            return Priority;
        }

        /// <summary>Vanilla only completes the current objective: one held back still ends once a suit is in time or on.</summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (!IsCompleted && CheckObjectiveState()) { IsCompleted = true; }
        }

        public override bool CheckObjectiveState() =>
            character.IsDead || !SuitRun.Sheltering(character) || HumanAIController.HasDivingSuit(character, 0f, requireOxygenTank: false);

        public override void Act(float deltaTime)
        {
            var target = SuitRun.RefugeOf(character);
            if (target != room)
            {
                RemoveSubObjective(ref goTo);
                room = target;
            }
            if (room == null || character.CurrentHull == room)
            {
                // There: wait (steering left alone it would drift with whatever vanilla's idle wants).
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(room, character, objectiveManager, repeat: false, getDivingGearIfNeeded: false) { SpeakIfFails = false },
                onCompleted: () => RemoveSubObjective(ref goTo),
                onAbandon: () =>
                {
                    SuitRun.Unreachable(character, room);
                    RemoveSubObjective(ref goTo);
                    room = null;
                });
        }

        public override void Reset()
        {
            base.Reset();
            goTo = null;
            room = null;
        }
    }
}
