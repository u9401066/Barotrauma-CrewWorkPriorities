// contract 2.22.5 C0 (SPEC-2.22.5 §10.2). Owner after fan-out: K4. Registered in Outcomes.Register ("查看") and appended to the
// [CWP RESULT] line (C0, integrator). Each returns "" until K4 writes it.
namespace CrewWorkPriorities
{
    /// <summary>The round report's survey line and its RESULT field (2.22.5 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"查看：線索 N，看過 s、過期 e；事故後先巡 h 間" ("" none this round). C0: "".</summary>
        internal static string SurveyReport() => "";

        /// <summary>The ASCII field of the [CWP RESULT] line (" clue_expired=…"). C0: "".</summary>
        internal static string SurveyResultFields() => "";
    }
}
