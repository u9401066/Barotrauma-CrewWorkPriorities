using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A caregiver with serious patients and nothing to give any of them (<see cref="MedBrief.StandbyPlace"/>): goes to
    /// the treatment bed (or, without one, the worst patient) and stays there instead of wandering or tidying, so the
    /// patients who step back find it in one place and it is where the medicine will be used once there is some. Below
    /// guns and repairs, above tidying; it steps aside for its own medical errands (making or fetching medicine), and
    /// for its ward round once that has waited the standby out (<see cref="Rounds.StandbyHolds"/>), and comes back.
    /// </summary>
    internal sealed class AIObjectiveStandBy : AIObjective
    {
        private const float CloseEnough = 150f;

        public override Identifier Identifier { get; set; } = "cwp medic standby".ToIdentifier();
        public override bool KeepDivingGearOn => true;

        private AIObjectiveGoTo goTo;
        private ISpatialEntity place;

        public AIObjectiveStandBy(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            var next = MedBrief.StandbyPlace(character);
            if (next == null)
            {
                Priority = 0f;
                IsCompleted = true;
                return Priority;
            }
            if (next != place)
            {
                place = next;
                RemoveSubObjective(ref goTo);
            }
            // Making or fetching medicine comes first: that is how this ends. A ward round under way does too: it only
            // runs here after waiting the standby out, and is over in minutes.
            bool errand = Rounds.TargetOf(character) != null;
            foreach (var o in objectiveManager.Objectives)
            {
                if (o != this && Managed.TryGet(o, out var info) && (info.Medical || info.Errand)) { errand = true; break; }
            }
            Priority = errand ? 0f : MedBrief.StandbyPriority;
            return Priority;
        }

        public override bool CheckObjectiveState() => MedBrief.StandbyPlace(character) == null;

        public override void Act(float deltaTime)
        {
            if (place == null) { return; }
            if (character.Submarine == place.Submarine && Vector2.DistanceSquared(character.WorldPosition, place.WorldPosition) < CloseEnough * CloseEnough)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            var target = place;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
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
        }
    }
}
