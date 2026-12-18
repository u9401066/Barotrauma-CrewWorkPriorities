// contract 2.22.6 C0 (SPEC-2.22.6 §3.9 "RescueGate cache", §4.3). Owner after fan-out: K2 (the per-second cache per (bot,
// patient), cleared on any FailMemory note for the pair). K1's Treat appraisal reads it. Hot path (tools/hotpaths.txt): no
// LINQ, no lambda, no allocation. C0: asks the gate itself every time (behaviour-equal).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The rescue gate's per-second answer for the board's appraisal (2.22.6 §3.9, P2).</summary>
    internal static partial class RescueGate
    {
        /// <summary><see cref="Allows"/>, cached per (bot, patient) for the current second. C0: not cached.</summary>
        internal static bool AllowsCached(Character bot, Character patient) => Allows(bot, patient);
    }
}
