// target: CrewWorkPriorities/CSharp/Shared/Medical/FirstAid/Patients.Board.cs
// contract 2.21.0 (base commit, revision 2). Filled by WP5 medical: the specs of the five medical kinds.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The medical kinds on the work board (2.21.0): Treat (who treats whom, by the caregiver order at strength 0, by
    /// medical skill with &lt;Medical caregivers="skill"&gt;), Carry (the stretcher and the drag to air; the bed transfer stays Surgery's in 2.21.0), SeekCare and
    /// SelfCare (pinned), and Help (g2: a runner brings the life-saver to a rescuer who stays at CPR). The publishers run on
    /// Resuscitation's 1 Hz update; the executor writes through FirstAidRules' existing patch points.
    /// </summary>
    internal static partial class Patients
    {
        /// <summary>
        /// The Treat kind's spec (owner-solved: the caregiver order, Patients.Treat.cs). No band (2.20.7's first-aid priorities
        /// and caps stand: the lease decides whom, not how urgently) and no park cap (the bot's one RescueAll also serves
        /// itself and the safety net). Present while it treats the patient, goes for something for them, drags them, or is
        /// treating itself or a life right now. Granted: the patient comes off its ignore list, the rescue gate's pause ends,
        /// and for a life it sorts again at once. Its RescueAll being current isn't presence (it treats others and itself
        /// too): a lease parked for absence resumes only on TreatPresent, else it expires and the order goes on.
        /// </summary>
        public static KindSpec TreatSpec() => new KindSpec(WorkKind.Treat)
        {
            ParkCap = false,
            SharedObjective = true,
            Present = lease => TreatPresent(lease?.Bot, PatientOf(lease)),
            OnGrant = TreatGranted,
        };

        /// <summary>The Carry kind's spec (owner-solved: the stretcher's helper pick); a carry that ends before it is done drops its stretcher objective.</summary>
        public static KindSpec CarrySpec() => new KindSpec(WorkKind.Carry)
        {
            OnEnd = Teamwork.CarryEnded,
        };

        /// <summary>The SeekCare kind's spec (pinned to the wounded bot; Casualty's own priority, no park cap).</summary>
        public static KindSpec SeekCareSpec() => new KindSpec(WorkKind.SeekCare) { ParkCap = false };

        /// <summary>The SelfCare kind's spec (pinned, advisory: published, never leased or bound).</summary>
        public static KindSpec SelfCareSpec() => new KindSpec(WorkKind.SelfCare);

        /// <summary>
        /// The Help kind's spec (board-solved: the runner for a life-saver during CPR, Resuscitation.Help.cs): anyone fit at
        /// home but the rescuer and the patient, by the seconds of the run; granted, the run starts and is bound; its
        /// hand-over keeps at least the downed's priority; a lease that ends early stops the run.
        /// </summary>
        public static KindSpec HelpSpec() => new KindSpec(WorkKind.Help)
        {
            Solver = KindSolver.Board,
            NeedOf = Resuscitation.HelpNeed,
            Cost = Resuscitation.HelpCost,
            Band = Resuscitation.HelpBand,
            Present = Resuscitation.HelpPresent,
            OnGrant = Resuscitation.HelpGranted,
            OnEnd = Resuscitation.HelpEnded,
        };

        /// <summary>The patient a medical lease is about (its key's target), null when gone.</summary>
        internal static Character PatientOf(BoardLease lease) =>
            lease != null && lease.Key.Target > 0 && lease.Key.Target <= ushort.MaxValue ? Entity.FindEntityByID((ushort)lease.Key.Target) as Character : null;

        /// <summary>The Treat task's key for a patient.</summary>
        internal static WorkKey TreatKey(Character patient) => new WorkKey(WorkKind.Treat, patient?.ID ?? 0);
    }
}
