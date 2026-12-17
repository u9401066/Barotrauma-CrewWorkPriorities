// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §21.2). Owner after fan-out: K1 (switch <CareFixes missingwhy>: says why per remedy).
// The signature is frozen: App/Incidents/Incidents.Crew.cs (K3) calls it.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Why a caregiver has nothing usable for a patient (2.22.2 §21.2).</summary>
    internal static partial class RescueGate
    {
        /// <summary>
        /// The "nothing usable" text for <paramref name="bot"/> and <paramref name="patient"/>. C0: the base text (K1 adds the
        /// reason per remedy: none aboard, kept for the critical, watched, in a pocket, locked, unsafe, ...).
        /// </summary>
        internal static string Explain(Character bot, Character patient) =>
            $"身上和船上拿得到的地方都沒有能用的東西：{MedicalKnowledge.Brief(patient, bot) ?? "?"}";
    }
}
