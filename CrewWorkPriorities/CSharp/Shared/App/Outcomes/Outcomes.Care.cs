// contract 2.22.6 C0 (SPEC-2.22.6 §10.2). Owner: the integrator (App), filled at the merges from the packages' accessors
// (NOTES-K1 醫療, NOTES-K3 出艙救援, NOTES-K4 做藥 and the 撤離 line's carry part). Registered in Outcomes.Register ("醫療",
// "出艙救援") and appended to the [CWP RESULT] line. Each returns "" until its package's merge writes it.
namespace CrewWorkPriorities
{
    /// <summary>The round report's medical and outside rescue lines and their RESULT fields (2.22.6 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"醫療：病人 N、計畫 M、死信 d（最常見原因：…）｜做藥（危機中）k｜延後治療 x（完成 y）｜選藥快取命中 h%" ("" none this round). C0: "".</summary>
        internal static string CareReport() => "";

        /// <summary>"出艙救援：N 次，帶回 a、換路 r、等掩護 w、放棄 g（最常見原因：…）；沉默放棄 0" ("" none this round). C0: "".</summary>
        internal static string OutsideReport() => "";

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" care_patients=… care_plans=… care_dead=… care_craft_crisis=…
        /// care_deferred=… care_memo_hit=… out_retry=… out_giveup=… out_silent=… evac_kept=… evac_dropped_intime=…"). C0: "".
        /// </summary>
        internal static string CareResultFields() => "";
    }
}
