using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>Walks (or swims) to the patient and injects the antibiotics it carries; backs off if an enemy gets close.</summary>
    internal sealed class AIObjectiveDose : AIObjective
    {
        private const float HandRange = 130f;

        public override Identifier Identifier { get; set; } = "cwp antibiotics".ToIdentifier();
        public override bool AllowOutsideSubmarine => true;
        public override bool AllowInAnySub => true;
        public override bool ConcurrentObjectives => true;
        public override bool KeepDivingGearOn => true;

        public readonly Character Patient;
        public bool Done { get; private set; }
        private readonly bool treat;
        private readonly float priority;
        private AIObjectiveEscortReach reach;

        public AIObjectiveDose(Character character, AIObjectiveManager objectiveManager, Character patient, bool treat, float priority)
            : base(character, objectiveManager, 1f)
        {
            AbandonWhenCannotCompleteSubObjectives = false;
            Patient = patient;
            this.treat = treat;
            this.priority = priority;
        }

        public override float GetPriority()
        {
            if (!Done && (!HuskMeds.StillNeeds(Patient, treat) || !HuskMeds.CarriesDose(character) || RearAid.EnemyNear(Patient)))
            {
                Done = true;
                Abandon = true;
            }
            Priority = Done ? 0f : priority;
            return Priority;
        }

        public override bool CheckObjectiveState() => Done && !Abandon;

        public override void Act(float deltaTime)
        {
            if (Done) { return; }
            if (reach != null && !subObjectives.Contains(reach)) { reach = null; }
            TryAddSubObjective(ref reach,
                () => new AIObjectiveEscortReach(character, objectiveManager, Patient,
                    () => Vector2.DistanceSquared(character.WorldPosition, Patient.WorldPosition) < HandRange * HandRange && character.CanSeeTarget(Patient),
                    () =>
                    {
                        var dose = HuskMeds.DoseOf(character);
                        if (dose == null || !HuskMeds.StillNeeds(Patient, treat)) { return false; }
                        HuskMeds.Inject(character, Patient, dose, treat, Husks.Strength(Patient, out _));
                        return true;
                    }, 45f, HandRange * 0.6f),
                onCompleted: () =>
                {
                    Done = true;
                    IsCompleted = true;
                },
                onAbandon: () =>
                {
                    Done = true;
                    Abandon = true;
                });
        }

        public override void Reset()
        {
            base.Reset();
            reach = null;
        }
    }
}
