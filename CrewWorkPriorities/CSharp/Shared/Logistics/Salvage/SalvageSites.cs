// contract 2.22.7 C0 (SPEC-2.22.7 §3.9, §4.3). Owner after fan-out: K3 (every body; WreckSalvage.Bundles.cs is K3's too).
// The signatures below are frozen: App/BoardKinds wires Tick into the actuator's 1 Hz monitors and Reset into the round reset,
// App/Outcomes prints RoundLine as 拾回. Until K3 merges: no site is known or salvageable (2.22.2's enemy-vessel salvage
// stands unchanged).
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 沉船遺跡拾回的地點 (2.22.7 §3.9, &lt;IncidentFixes salvagewrecks&gt;): which wrecks and ruins the crew has stood in this round
    /// (known, I3), which are dead, clear of able hostiles for Hysteresis.SalvageClear and still near our sub (Hysteresis.SubStill),
    /// and each site's hands and bot-seconds budget. Bots never explore for salvage; never an outpost, a friendly or neutral sub.
    /// </summary>
    internal static class SalvageSites
    {
        /// <summary>The reason a site is not salvageable until K3 fills the rules.</summary>
        private const string NotYet = "2.22.7 未完成";

        /// <summary>A crew character (player or bot) has stood in one of the sub's hulls this round. C0: false.</summary>
        internal static bool Visited(Submarine sub) => false;

        /// <summary>
        /// The site may be salvaged now (§3.9 rules 1-6); <paramref name="why"/> the first rule that fails, in words. C0: false,
        /// "2.22.7 未完成".
        /// </summary>
        internal static bool Salvageable(Submarine sub, out string why)
        {
            why = NotYet;
            return false;
        }

        /// <summary>Once a second (the actuator's monitors): who stands in which site, hostile sightings, our sub's motion. C0: nothing.</summary>
        internal static void Tick(double now) { }

        /// <summary>The round line 拾回 (§10.2; "" prints nothing). C0: "".</summary>
        internal static string RoundLine() => "";

        /// <summary>Round start: forgets the sites. C0: nothing.</summary>
        internal static void Reset() { }
    }
}
