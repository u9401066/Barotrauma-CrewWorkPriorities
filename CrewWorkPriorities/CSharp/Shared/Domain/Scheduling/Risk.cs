// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.4). Owner after fan-out: K2 (the caps; HazardMap gives the terms). Pure.
// CWP102: no float literal here other than 0, 1, 0.5. The game-side query of a lease's risk is HazardMap.RiskOf (Board):
// the spec's "Risk.Of(bot, lease)" can't live in a pure Domain class.
namespace CrewWorkPriorities
{
    /// <summary>The rescuer's own risk (2.22.2 §4.4): terms combined, and the rules of engagement as caps by class.</summary>
    internal static class Risk
    {
        /// <summary>1 − Π(1 − p) over the terms.</summary>
        public static float Combine(in RiskParts p) =>
            1f - (1f - p.Pressure) * (1f - p.Drowning) * (1f - p.LowAir) * (1f - p.Fire) * (1f - p.Radiation) * (1f - p.Hostile) * (1f - p.Lane);

        /// <summary>
        /// C0 stub: every risk is within its cap (as the base, which has no risk term). K2 writes §4.4's caps: Life and Ship
        /// R ≤ min(RiskCapLife, RoeShare × savable lives), Station and below R ≤ RiskCapProperty, a lost target R = 0.
        /// </summary>
        public static bool WithinCap(WorkClass cls, float risk, float savableLives, Weights w, out string why)
        {
            why = null;
            return true;
        }
    }
}
