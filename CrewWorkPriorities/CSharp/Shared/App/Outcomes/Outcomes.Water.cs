// contract 2.22.5 C0 (SPEC-2.22.5 §10.2). Owner after fan-out: K1. Registered in Outcomes.Register ("開放水域") and appended to
// the [CWP RESULT] line (C0, integrator). Each returns "" until K1 writes it.
namespace CrewWorkPriorities
{
    /// <summary>The round report's open-water line and its RESULT fields (2.22.5 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"開放水域：求援 N 次（有人去 a、死信 b：最常見「理由」）；舊規則不同 d；舊增援自己派 0" ("" none this round). C0: "".</summary>
        internal static string WaterReport() => "";

        /// <summary>The ASCII fields of the [CWP RESULT] line (" water_cover=… water_nobody=… water_diff=…"). C0: "".</summary>
        internal static string WaterResultFields() => "";
    }
}
