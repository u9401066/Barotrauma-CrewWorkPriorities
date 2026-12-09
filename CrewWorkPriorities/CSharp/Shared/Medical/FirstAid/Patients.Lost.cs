// contract 2.21.1 (base commit). Owner after fan-out: Q4 medical (fills the evidence); the record is Audit.Lost (Q1).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>2.21.1 (1g): the evidence of a patient lost while the crew watched them (who was near and free, who treated, the lease, the clock).</summary>
    internal static partial class Patients
    {
        /// <summary>
        /// The words of a lost patient's evidence, from the near-watch record (<paramref name="freeSince"/>: since when a free
        /// crewmate stood in their room, NaN never; <paramref name="treatedAt"/>: when anyone last treated them; <paramref name="free"/>:
        /// who that free crewmate was). Base stub: empty (Audit.Lost then records only the death).
        /// </summary>
        internal static string LostEvidence(Character patient, double freeSince, double treatedAt, string free) => "";
    }
}
