using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who goes to a patient: whether a medic is free for them, or the helper nearby should, and who treats whom right now.</summary>
    internal static class MedicDuty
    {
        /// <summary>Within this distance of the patient a medic takes over from a first-aider.</summary>
        private const float HandoffRange = 150f;

        /// <summary>
        /// A medic (or the acting medic) who could take care of <paramref name="patient"/>: available, not tied up by a
        /// player order, not treating someone else and not busy fetching gear, fighting or fleeing. For the player and
        /// urgent patients the medic must also be no farther than <paramref name="helper"/>, so the nearest one goes.
        /// </summary>
        public static bool HasFreeMedicFor(Character patient, Character helper = null) => WorldState.caregivers.Any(m =>
        {
            if (m == patient || m == helper || !WorldState.IsAvailable(m) || m.AIController is not HumanAIController ai) { return false; }
            var order = ai.ObjectiveManager.CurrentOrder;
            if (order != null && order is not AIObjectiveRescueAll && !(order is AIObjectiveEscort { OnStandby: true })) { return false; }
            var treating = RescueTarget(ai);
            if (treating != null && treating != patient) { return false; }
            if (treating == null && Occupied(ai)) { return false; }
            return MedicFirst(m, patient, helper);
        });

        /// <summary>The medic rather than the helper: not urgent, or the medic is as close (or already at the patient).</summary>
        public static bool MedicFirst(Character medic, Character patient, Character helper)
        {
            if (helper == null || !(Patients.IsVipPatient(patient) || Patients.IsUrgentPatient(patient))) { return true; }
            return Distance(medic, patient) <= System.Math.Max(Distance(helper, patient), HandoffRange);
        }

        /// <summary>Vanilla's rescue distance: climbing counts double.</summary>
        private static float Distance(Character a, Character b) =>
            System.Math.Abs(a.WorldPosition.X - b.WorldPosition.X) + System.Math.Abs(a.WorldPosition.Y - b.WorldPosition.Y) * 2f;

        /// <summary>Doing something it ranks above first aid right now (waiting out the water without a suit too: SuitRun).</summary>
        private static bool Occupied(HumanAIController ai)
        {
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && (Managed.TryGet(current, out _) || current is AIObjectiveFindDivingGear or AIObjectiveCombat or AIObjectiveFindSafety or AIObjectiveAirPocket);
        }

        /// <summary>Who the bot is currently treating (null if it isn't doing first aid right now).</summary>
        public static Character RescueTarget(HumanAIController ai) =>
            ai.ObjectiveManager.CurrentObjective is AIObjectiveRescueAll all && all.SubObjectives.FirstOrDefault() is AIObjectiveRescue rescue
                ? rescue.Target
                : null;
    }
}
