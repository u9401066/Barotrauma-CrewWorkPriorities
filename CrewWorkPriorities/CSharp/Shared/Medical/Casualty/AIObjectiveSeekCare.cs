using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Goes to the nearest medic aboard and waits there to be treated (stands still once the medic is on it).</summary>
    internal sealed class AIObjectiveSeekCare : AIObjective
    {
        private const float CloseEnough = 120f;
        /// <summary>A medic coming for it this close: stop and let them reach it.</summary>
        private const float ComingClose = 600f;

        public override Identifier Identifier { get; set; } = "cwp seek care".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool KeepDivingGearOn => true;
        public override bool ConcurrentObjectives => true;

        private AIObjectiveGoTo goTo;
        private Character medic;
        private bool announced;

        public AIObjectiveSeekCare(Character character, AIObjectiveManager objectiveManager) : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
        }

        public override float GetPriority()
        {
            Priority = Casualty.IsWounded(character) && !character.IsIncapacitated ? Casualty.SeekPriority : 0f;
            if (Priority <= 0f) { IsCompleted = true; }
            return Priority;
        }

        public override bool CheckObjectiveState() => !Casualty.IsWounded(character);

        public override void Act(float deltaTime)
        {
            // 2.21.0: the holder of its Treat lease when the work board's Treat is on (Casualty.Partner), else the nearest caregiver.
            var next = Casualty.Partner(character);
            if (next == null)
            {
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (next != medic)
            {
                medic = next;
                RemoveSubObjective(ref goTo);
                announced = false;
            }
            float distance = Vector2.Distance(character.WorldPosition, medic.WorldPosition);
            bool coming = medic.AIController is HumanAIController ai && MedicDuty.RescueTarget(ai) == character && distance < ComingClose;
            if (distance < CloseEnough || coming || character.SelectedBy != null)
            {
                // Hold still: being treated, or the medic is on the way.
                RemoveSubObjective(ref goTo);
                SteeringManager.Reset();
                return;
            }
            if (!announced)
            {
                announced = true;
                Log.Detail(LogArea.Medical, $"[CWP 傷兵] {character.Name} 去找 {medic.Name}（{Storage.HullName(medic.CurrentHull)}，{distance / 100f:0} 公尺）治療", Color.LightBlue);
            }
            var target = medic;
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: true, getDivingGearIfNeeded: true, priorityModifier: 1f, minimumCloseEnoughDistance: CloseEnough)
                {
                    AllowGoingOutside = false,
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
