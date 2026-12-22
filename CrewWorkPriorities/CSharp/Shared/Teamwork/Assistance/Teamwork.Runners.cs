// contract 2.22.10.2 C0 (SPEC-2.22.10.2 §1.3, §2 C0 and K3.1; the scope proposal's WP-D): who may run an errand for a
// patient, and what the run costs that patient. Signature frozen at C0; filled by K3: a caregiver, a Treat or Surgery lease
// holder, the operation's hands or a surgeon a waiting operation may get costs the patient its absence, so the board picks it
// only when nobody else can go (a cost, not a ban: a ship with one medic still gets its life-saver; the scope proposal's WP-D
// risk). Asked by Resuscitation.HelpCost (the CPR runner's bid), the board's AppraiseHelp (Teamwork's errands) and
// Teamwork.LifeSaver's Usable (the run's own test).
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Teamwork's runner rule for medical errands (2.22.10.2 C0 contract, K3 fills).</summary>
    internal static partial class Teamwork
    {
        /// <summary>The runner's leases, read without allocating (reused).</summary>
        private static readonly List<BoardLease> runnerLeases = new List<BoardLease>();

        /// <summary>
        /// APPROX A-10.13 (A2's WorkTreat, 30 s): what a caregiver's errand costs a patient who needs a medic now: the treatment it
        /// puts off by that much (2.22.10.2 K3; in the 12-21 round the one medic who could operate was sent for an AutoPulse). A
        /// constant, not the patient's own clock (2.22.10.2 review spec-11; the real wait is a 2.23 item).
        /// </summary>
        private static float CareWait => Weights.Default.WorkTreat;

        /// <summary>
        /// APPROX A-10.14: twice <see cref="CareWait"/> for the hands a patient's care is already in (a Treat, surgery or closing lease,
        /// the operation's hands, a surgeon a waiting operation may get): the work broken off, walked away from and taken up again.
        /// </summary>
        private static float HoldWait => 2f * Weights.Default.WorkTreat;

        /// <summary>
        /// <paramref name="runner"/> may run an errand for <paramref name="patient"/>: a managed bot at home, able, not the patient,
        /// not badly hurt, not off duty, a hand free. <paramref name="waitSeconds"/>: what its run costs the patient in waiting
        /// (added to the runner's trip; 0 for an assistant or anyone the patient isn't waiting for): see <see cref="RunWait"/>.
        /// </summary>
        internal static bool MayRun(Character runner, Character patient, out float waitSeconds)
        {
            waitSeconds = 0f;
            if (runner == null || runner == patient || !Config.IsManagedBot(runner) || !WorldState.IsAvailable(runner) || !HomeScope.IsAtHome(runner) ||
                Casualty.IsWounded(runner) || Triage.OffDuty(runner) || !WorldState.HasHands(runner, both: false))
            {
                return false;
            }
            waitSeconds = RunWait(runner, patient, out _);
            return true;
        }

        /// <summary>
        /// What sending <paramref name="runner"/> costs in a patient's waiting (seconds; 0: nobody waits for it), and in words why
        /// (null with 0): a Treat lease, a surgery or closing lease, or the hands of an operation (<see cref="HoldWait"/>: its
        /// patient's care stops); a caregiver while an operation waits for a surgeon (this patient's or an urgent one: a surgeon it may get,
        /// <see cref="HoldWait"/>) or needs a medic now, down or on a clock (<see cref="CareWait"/>). No allocation: the board
        /// asks it per bot per bid (the words are constants).
        /// </summary>
        internal static float RunWait(Character runner, Character patient, out string why)
        {
            why = null;
            if (runner == null) { return 0f; }
            if (HoldsCare(runner, out why)) { return HoldWait; }
            if (!WorldState.IsCaregiver(runner) || patient == null || patient.Removed || patient.IsDead) { return 0f; }
            if (SurgeonWanted(patient, Timing.TotalTime))
            {
                why = "是病人在等的主刀人選";
                return HoldWait;
            }
            if (patient.IsIncapacitated || !double.IsInfinity(Triage.Deadline(patient)))
            {
                why = "是醫官，病人也等著治療";
                return CareWait;
            }
            return 0f;
        }

        /// <summary>
        /// An operation waits for a surgeon a caregiver may be (a fresh want not under way: this patient's, or any urgent one,
        /// SurgeryNeed's Life); the board picks the surgeon later, so every caregiver counts. A struct enumerator, no allocation.
        /// </summary>
        private static bool SurgeonWanted(Character patient, double now)
        {
            foreach (var w in Surgery.WantList)
            {
                if ((w.Patient == patient || w.Life) && Surgery.WantOf(w.Patient, now) != null) { return true; }
            }
            return false;
        }

        /// <summary>The runner's hands are in someone's care now: an operation it is the hands of, a Treat, surgery or closing lease.</summary>
        private static bool HoldsCare(Character runner, out string why)
        {
            why = null;
            if (Surgery.Operates(runner))
            {
                why = "正在開刀";
                return true;
            }
            Leases.AllInto(runner, runnerLeases);
            foreach (var l in runnerLeases)
            {
                if (l.Kind == WorkKind.Treat)
                {
                    why = "正在救治傷患";
                    break;
                }
                if (l.Kind == WorkKind.Job && (l.Key.Sub == SurgeryJobs.OperateSource || l.Key.Sub == SurgeryJobs.CloseSource))
                {
                    why = "接了開刀或縫合";
                    break;
                }
            }
            runnerLeases.Clear();
            return why != null;
        }
    }
}
