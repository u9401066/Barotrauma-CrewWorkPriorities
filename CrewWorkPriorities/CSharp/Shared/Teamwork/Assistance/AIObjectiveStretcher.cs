using Barotrauma;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Drags a downed crewmate (or passenger) to a room where they get treated sooner, then lets go.</summary>
    internal sealed class AIObjectiveStretcher : AIObjective
    {
        private const int MaxLostGrips = 4;
        private const int MaxGoToFailures = 3;
        private const double RetryDelay = 1.5;

        public override Identifier Identifier { get; set; } = "cwp stretcher".ToIdentifier();
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;

        public readonly Character Patient;
        private const double ArrivedLimit = 6.0;

        private readonly Hull destination;
        /// <summary>A path node near the middle of the room: dragged there, the patient ends up inside, not in the doorway.</summary>
        private readonly ISpatialEntity deepPoint;
        private readonly float priority;
        private AIObjectiveGoTo goTo;
        private bool finished, wasHolding;
        private int lostGrips, goToFailures;
        private double nextGoTo, arrivedAt = double.NaN;

        public AIObjectiveStretcher(Character character, AIObjectiveManager objectiveManager, Character patient, Hull destination, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.destination = destination;
            this.priority = priority;
            deepPoint = WayPoint.WayPointList
                .Where(w => w.CurrentHull == destination && w.SpawnType == SpawnType.Path)
                .OrderBy(w => Vector2.DistanceSquared(w.WorldPosition, destination.WorldPosition))
                .FirstOrDefault() ?? (ISpatialEntity)destination;
        }

        public override float GetPriority()
        {
            if (!finished)
            {
                if (Patient == null || Patient.Removed || Patient.IsDead) { Finish(false); }
                // Back on their feet, or someone else (the medic) took hold of them.
                else if (!Patient.IsIncapacitated) { Finish(true); }
                else if (Patient.SelectedBy != null && Patient.SelectedBy != character) { Finish(true); }
                // The medic got here: vanilla first aid won't touch a patient someone is holding.
                else if (Teamwork.BeingTreated(Patient, character, 300f)) { Finish(true); }
                else if (!Teamwork.Safe(destination) && character.SelectedCharacter == Patient) { Finish(false); }
            }
            Priority = finished ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => finished && !Abandon;

        public override void Act(float deltaTime)
        {
            if (finished) { return; }
            double now = Timing.TotalTime;
            bool holding = character.SelectedCharacter == Patient;
            if (wasHolding && !holding && ++lostGrips > MaxLostGrips)
            {
                Finish(false);
                return;
            }
            wasHolding = holding;
            if (holding && Patient.CurrentHull == destination)
            {
                character.DeselectCharacter();
                DebugConsole.NewMessage($"[CWP 協作] 傷患後送：{character.Name} 把 {Patient.Name} 拖到 {destination.DisplayName?.Value} 了", Color.LightGreen);
                Finish(true);
                return;
            }
            if (holding && !double.IsNaN(arrivedAt) && now - arrivedAt > ArrivedLimit)
            {
                // At the spot but the patient won't come through (stuck in a doorway): where they are is fine if it's safe.
                Finish(Teamwork.Safe(Patient.CurrentHull));
                return;
            }
            var target = holding ? deepPoint : Patient;
            if (goTo != null && goTo.Target != target) { RemoveSubObjective(ref goTo); }
            if (!holding && character.CanInteractWith(Patient))
            {
                RemoveSubObjective(ref goTo);
                character.SelectCharacter(Patient);
                wasHolding = true;
                return;
            }
            if (now < nextGoTo) { return; }
            TryAddSubObjective(ref goTo,
                () => new AIObjectiveGoTo(target, character, objectiveManager, repeat: false, getDivingGearIfNeeded: true, priorityModifier: 1f,
                    minimumCloseEnoughDistance: holding ? 120f : 90f)
                {
                    SpeakIfFails = false,
                    IsFollowOrder = !holding
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref goTo);
                    if (character.SelectedCharacter == Patient && double.IsNaN(arrivedAt)) { arrivedAt = Timing.TotalTime; }
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref goTo);
                    nextGoTo = Timing.TotalTime + RetryDelay;
                    if (++goToFailures >= MaxGoToFailures) { Finish(false); }
                });
        }

        private void LetGo()
        {
            if (character.SelectedCharacter == Patient) { character.DeselectCharacter(); }
        }

        // Pulled away (an order, a fight, diving gear), abandoned or done: never walk off still dragging the patient.
        public override void OnDeselected()
        {
            LetGo();
            wasHolding = false;
            arrivedAt = double.NaN;
            base.OnDeselected();
        }

        public override void OnAbandon()
        {
            LetGo();
            base.OnAbandon();
        }

        public override void OnCompleted()
        {
            LetGo();
            base.OnCompleted();
        }

        private void Finish(bool success)
        {
            if (finished) { return; }
            finished = true;
            LetGo();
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
