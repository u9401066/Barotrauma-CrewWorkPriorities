// contract 2.22.5 C0 (SPEC-2.22.5 §10.2). Owner after fan-out: K1. Registered in Outcomes.Register ("開放水域") and appended to
// the [CWP RESULT] line (C0, integrator). 2.22.5 K1: written from Boarding.Water's round counts and Escort's old-loop sends.
namespace CrewWorkPriorities
{
    /// <summary>The round report's open-water line and its RESULT fields (2.22.5 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// "開放水域：求援 N 次（有人去 a、死信 b：最常見「理由」）；舊規則不同 d；舊增援自己派 s[；敵船空檔舊規則派 g]" ("":
        /// waterparty off and nothing this round: the 2.22.4 report).
        /// </summary>
        internal static string WaterReport()
        {
            int asks = Boarding.Water.Requests, covered = Boarding.Water.Covered, dead = Boarding.Water.DeadLetters;
            int diff = Boarding.Water.Diff, own = Escort.OwnSends;
            if (!Fixes.IncidentWaterParty.On && asks == 0 && diff == 0) { return ""; }
            string top = Boarding.Water.TopReason();
            string deadPart = dead > 0 && top.Length > 0 ? $"死信 {dead}：最常見「{top}」" : $"死信 {dead}";
            // 2.22.5 recheck 4 (r4b-1): the old loop's sends for a charge on an enemy vessel no publisher answered.
            string gap = Escort.GapSends > 0 ? $"；敵船空檔舊規則派 {Escort.GapSends}" : "";
            return $"開放水域：求援 {asks} 次（有人去 {covered}、{deadPart}）；舊規則不同 {diff}；舊增援自己派 {own}{gap}";
        }

        /// <summary>The ASCII fields of the [CWP RESULT] line (" water_cover=… water_nobody=… water_diff=…").</summary>
        internal static string WaterResultFields() =>
            $" water_cover={Boarding.Water.Covered} water_nobody={Boarding.Water.Nobody} water_diff={Boarding.Water.Diff}";
    }
}
