// contract 2.22.4 C0 (SPEC-2.22.4 §10.2, §11). Owner after fan-out: K3. Registered in Outcomes.Register and appended to the
// [CWP RESULT] line (C0, integrator); both return "" until K3 writes them.
namespace CrewWorkPriorities
{
    /// <summary>The round report's breach and fire incident line, and its RESULT fields (2.22.4 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// "事故：破洞 b（控制 bc、沒人管 bu）、火災 f（撲滅 fc、沒人管 fu）；沒說原因的沒人管 0" ("": none). C0: "".
        /// </summary>
        internal static string HazardReport() => "";

        /// <summary>The ASCII fields of the [CWP RESULT] line (" inc_breach=… inc_fire=… inc_unexplained=…"). C0: "".</summary>
        internal static string IncidentResultFields() => "";
    }
}
