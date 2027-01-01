using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Who goes to a patient: whether a medic is free for them, or the helper nearby should, and who treats whom right now.</summary>
    internal static partial class MedicDuty
    {
        /// <summary>
        /// A medic (or the acting medic) who could take care of <paramref name="patient"/>: available, not tied up by a
        /// player order, not treating someone else and not busy fetching gear, fighting or fleeing. For the player and
        /// urgent patients the medic must also be no farther than <paramref name="helper"/>, so the nearest one goes.
        /// 2.21.1: and the medic has something to give there (<see cref="RescueGate.Allows"/>; 12-09 20:49:43: the medic had
        /// nothing and the other seven left the patient to it).
        /// </summary>
        public static bool HasFreeMedicFor(Character patient, Character helper = null) =>
            WorldState.caregivers.Any(m => m != patient && m != helper && FreeFor(m, patient) && MedicFirst(m, patient, helper) && RescueGate.Allows(m, patient));

        /// <summary>
        /// This caregiver could take care of <paramref name="patient"/> now (<see cref="HasFreeMedicFor"/> without the
        /// distance rule): available, no player order but first aid (or an escort on standby), not treating someone else,
        /// not busy fetching gear, fighting or fleeing.
        /// </summary>
        public static bool FreeFor(Character m, Character patient)
        {
            if (!WorldState.IsAvailable(m) || m.AIController is not HumanAIController ai) { return false; }
            var order = ai.ObjectiveManager.CurrentOrder;
            if (order != null && order is not AIObjectiveRescueAll && !(order is AIObjectiveEscort { OnStandby: true })) { return false; }
            var treating = RescueTarget(ai);
            if (treating != null && treating != patient) { return false; }
            return treating != null || !Occupied(ai);
        }

        /// <summary>The medic rather than the helper: not urgent, or the medic is as close (or already at the patient).</summary>
        public static bool MedicFirst(Character medic, Character patient, Character helper)
        {
            if (helper == null || !(Patients.IsVipPatient(patient) || Patients.IsUrgentPatient(patient))) { return true; }
            return Distance(medic, patient) <= System.Math.Max(Distance(helper, patient), Patients.HandoffRange);
        }

        /// <summary>Vanilla's rescue distance: climbing counts double.</summary>
        private static float Distance(Character a, Character b) =>
            System.Math.Abs(a.WorldPosition.X - b.WorldPosition.X) + System.Math.Abs(a.WorldPosition.Y - b.WorldPosition.Y) * 2f;

        /// <summary>Doing something it ranks above first aid right now (waiting out the water without a suit too: SuitRun).</summary>
        private static bool Occupied(HumanAIController ai)
        {
            var current = ai.ObjectiveManager.CurrentObjective;
            return current != null && (Executor.Trips.TryGet(current, out _) || current is AIObjectiveFindDivingGear or AIObjectiveCombat or AIObjectiveFindSafety or AIObjectiveAirPocket);
        }

        /// <summary>
        /// 2.20.7 (&lt;Resuscitation holdguns&gt;): a caregiver saving an urgent patient of the crew's care (a crewmate, a
        /// passenger, a dweller: <see cref="Patients.InCare"/>, <see cref="Patients.IsUrgent"/>) isn't pulled to a gun by
        /// the profile's weapons task or battle stations: in play the medic went back to the turret 27 times in four minutes
        /// while a passenger in cardiac trouble waited, and she died. It holds for <see cref="GunHold"/> s after the rescue
        /// last ran (a rescue dropped for a second and taken up again doesn't hand the medic to the gun meanwhile). Not when
        /// the sub is in a fight and nobody else could man a gun. <paramref name="why"/>: for the log.
        /// </summary>
        internal static bool KeptFromGuns(Character medic, out string why)
        {
            why = null;
            if (!Resuscitation.Settings.HoldGuns || !NoteSaving(medic)) { return false; }
            double now = GameClock.Now;
            if (!saving.TryGetValue(medic, out var last) || now - last.At > GunHold || last.Patient.Removed || last.Patient.IsDead || !Patients.IsUrgent(last.Patient))
            {
                saving.Remove(medic);
                return false;
            }
            // Under attack with nobody else to man a gun: the gun after all.
            if (WorldState.InCombat && !Gunnery.PostCrew().Any(c => c != medic && !WorldState.IsCaregiver(c))) { return false; }
            why = $"正在搶救{Patients.KindName(Patients.KindOf(last.Patient))} {last.Patient.Name}（危急：{Patients.UrgencyOf(last.Patient) ?? "?"}）";
            if (!gunNoted.TryGetValue(medic, out double noted) || now - noted > 60.0)
            {
                gunNoted[medic] = now;
                Log.Line($"[CWP 急救] {medic.Name} 不去砲位：{why}{(WorldState.InCombat ? "；戰鬥中，但還有別人能開砲" : "")}", Color.LightBlue);
            }
            return true;
        }

        /// <summary>Remembers when this caregiver last ran a rescue of an urgent patient in the crew's care (asked once a second, and by <see cref="KeptFromGuns"/>). False: not a caregiver bot.</summary>
        internal static bool NoteSaving(Character medic)
        {
            if (medic == null || !WorldState.IsCaregiver(medic) || medic.AIController is not HumanAIController ai) { return false; }
            var patient = RescueTarget(ai);
            if (patient != null && patient != medic && Patients.InCare(patient, medic) && Patients.IsUrgent(patient)) { saving[medic] = (patient, GameClock.Now); }
            return true;
        }

        /// <summary>A turret job (the profile's weapons task, the watch, a battle station): what <see cref="KeptFromGuns"/> holds back.</summary>
        internal static bool IsGunJob(AIObjective objective) =>
            Gunnery.IsPost(objective) || Gunnery.IsWatch(objective) || (objective is AIObjectiveOperateItem operate && operate.Component is Turret);

        /// <summary>Seconds a medic's urgent rescue keeps it from the guns after it last ran.</summary>
        private const double GunHold = 15.0;
        private static Dictionary<Character, (Character Patient, double At)> saving => Mine.saving;
        private static Dictionary<Character, double> gunNoted => Mine.gunNoted;

        /// <summary>A live escort rescue at the patient. An old dose, an order or a trip for supplies does not hold the case.</summary>
        internal static Character EscortHand(Character patient)
        {
            if (patient == null || patient.Removed || patient.IsDead) { return null; }
            var hand = patient.SelectedBy ?? Escort.LastHelper(patient);
            return EscortAtSide(hand, patient) ? hand : null;
        }

        internal static bool EscortAtSide(Character c, Character patient)
        {
            if (patient == null || patient.Removed || patient.IsDead || c == null || c == patient || c.Removed || c.IsDead || c.IsIncapacitated ||
                c.AIController is not HumanAIController ai || ai.ObjectiveManager.CurrentObjective is not AIObjectiveEscort escort ||
                escort.Abandon || !Config.IsManagedBot(c)) { return false; }
            if (escort.Watching(patient)) { return true; }
            if (escort.Treating != patient || escort.SubObjectives.FirstOrDefault() is not AIObjectiveRescue rescue || rescue.Target != patient ||
                rescue.SourceObjective != escort || rescue.Abandon) { return false; }
            bool held = c.SelectedCharacter == patient && patient.SelectedBy == c;
            bool free = c.SelectedCharacter == null && patient.SelectedBy == null;
            if (!EscortContact(rescue.SubObjectives.Any(), held, free, c.CurrentHull != null && c.CurrentHull == patient.CurrentHull,
                Vector2.DistanceSquared(c.WorldPosition, patient.WorldPosition))) { return false; }
            // A nearby helper cannot cover an arrest while nobody is actually resuscitating the patient.
            return Resuscitation.UncoveredArrest(patient) == null || Resuscitation.CprWithin(patient, 1.5);
        }

        /// <summary>AIObjectiveRescue.Act uses 200 px for interaction. Between doses stay within the closer handoff range.</summary>
        internal static bool EscortContact(bool childBusy, bool held, bool free, bool sameRoom, float distanceSquared) =>
            !childBusy && (held ? distanceSquared <= 200f * 200f : free && sameRoom && distanceSquared <= Patients.HandoffRange * Patients.HandoffRange);

        /// <summary>Who the bot is currently treating (null if it isn't doing first aid right now).</summary>
        public static Character RescueTarget(HumanAIController ai) =>
            ai.ObjectiveManager.CurrentObjective is AIObjectiveRescueAll all && all.SubObjectives.FirstOrDefault() is AIObjectiveRescue rescue
                ? rescue.Target
                : null;
    }
}
