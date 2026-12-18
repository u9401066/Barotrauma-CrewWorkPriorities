// contract 2.22.6 C0 (SPEC-2.22.6 §10.2). Owner: the integrator (App), filled at the merges from the packages' accessors
// (NOTES-K1 醫療, NOTES-K2 選藥快取, NOTES-K3 出艙救援, NOTES-K4 做藥 and the 撤離 line's carry part). Registered in
// Outcomes.Register ("醫療", "出艙救援") and appended to the [CWP RESULT] line.
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>The round report's medical and outside rescue lines and their RESULT fields (2.22.6 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// "醫療：病人 N、計畫 M、死信 d（最常見原因：…）｜做藥（危機中）k｜延後治療 x（完成 y）｜選藥快取命中 h%" ("" none this
        /// round). K1's head and 延後治療 part (NOTES-K1 §2) while a patient had a plan; the other parts alone after "醫療：" with
        /// careplan off.
        /// </summary>
        internal static string CareReport()
        {
            string head = CarePlan.ReportHead();
            string rest = Join(CraftPart(), Join(head.Length > 0 ? CarePlan.ReportDeferred() : "", MemoPart()));
            if (head.Length == 0) { return rest.Length == 0 ? "" : "醫療：" + rest; }
            return Join(head, rest);
        }

        /// <summary>K4's part (NOTES-K4 §1): "做藥（危機中）k", the crisis craft grants this round ("" none).</summary>
        private static string CraftPart() => MedicalCrafting.CrisisCrafts > 0 ? $"做藥（危機中）{MedicalCrafting.CrisisCrafts}" : "";

        /// <summary>The non-empty parts joined by "｜".</summary>
        private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + "｜" + b;

        /// <summary>K2's part (NOTES-K2 §3.5): "選藥快取命中 h%（抽查 s、不符 m）｜急救判定快取命中 g%" ("" nothing asked this round).</summary>
        private static string MemoPart()
        {
            string memo = MemoSuitable.Lookups > 0
                ? $"選藥快取命中 {MemoSuitable.HitPercent}%（抽查 {MemoSuitable.Samples}、不符 {MemoSuitable.Mismatches}）" : "";
            if (RescueGate.CacheAsks == 0) { return memo; }
            string gate = $"急救判定快取命中 {100.0 * RescueGate.CacheHits / RescueGate.CacheAsks:0}%";
            return Join(memo, gate);
        }

        /// <summary>
        /// "出艙救援：N 次，帶回 a、換路 r、等掩護 w、放棄 g（最常見原因：…）；沉默放棄 0" ("" no run and no give-up this round;
        /// NOTES-K3 §2.3: the board's machine runs only, rescueboard and outsideretry on).
        /// </summary>
        internal static string OutsideReport()
        {
            int n = OutsideRescue.RunCount;
            if (n == 0 && OutsideRescue.GaveUp == 0) { return ""; }
            string top = OutsideRescue.TopGiveUp;
            return $"出艙救援：{n} 次，帶回 {OutsideRescue.Brought}、換路 {OutsideRescue.Retries}、等掩護 {OutsideRescue.Waited}、放棄 {OutsideRescue.GaveUp}"
                + (top.Length > 0 ? $"（最常見原因：{top}）" : "") + $"；沉默放棄 {OutsideRescue.Silent}";
        }

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" care_patients=… care_plans=… care_dead=… care_craft_crisis=…
        /// care_deferred=… care_memo_hit=… out_retry=… out_giveup=… out_silent=… evac_kept=… evac_dropped_intime=…").
        /// </summary>
        internal static string CareResultFields() =>
            string.Format(CultureInfo.InvariantCulture, " care_patients={0} care_plans={1} care_dead={2} care_craft_crisis={3} care_deferred={4}"
                + " care_memo_hit={5} out_retry={6} out_giveup={7} out_silent={8} evac_kept={9} evac_dropped_intime={10}",
                CarePlan.PatientCount, CarePlan.Plans, CarePlan.DeadLetters, MedicalCrafting.CrisisCrafts, CarePlan.FollowUps,
                MemoSuitable.HitPercent, OutsideRescue.Retries, OutsideRescue.GaveUp, OutsideRescue.Silent, SuitRun.CarriesKept, SuitRun.DroppedInTime);
    }
}
