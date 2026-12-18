// contract 2.22.5 C0 (SPEC-2.22.5 §3.1 W2, §4.3). Owner after fan-out: K1. The spec places these two members in
// Escort.Reinforce.cs; that file is 388 lines, so C0 put them in this new part (same class, K1 owns both files). With
// <IncidentFixes waterparty> on, the Reinforce send loop is skipped (K1) and the old HelpRule runs here as a counted shadow,
// every 5 s, without LINQ (hot path: tools/hotpaths.txt). C0 body: neutral.
namespace CrewWorkPriorities
{
    /// <summary>The escort's old reinforcement rule as a shadow of the board's water offers (2.22.5 W2).</summary>
    internal static partial class Escort
    {
        /// <summary>Sends by the old Reinforce loop this round (0 while waterparty is on: self-check 開放水域 b).</summary>
        internal static int OwnSends { get; private set; }

        /// <summary>
        /// Every 5 s with waterparty on: HelpRule for each of Parties(), compared with Boarding.Water.Covers; each disagreement
        /// is one Detail line "[CWP 增援] 舊規則/工作板不同：…" and counted (water_diff). C0: nothing.
        /// </summary>
        internal static void ShadowHelp(double now)
        {
        }
    }
}
