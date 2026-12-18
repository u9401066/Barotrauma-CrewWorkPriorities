// contract 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.3). Owner after fan-out: K3 (per hull, the signals of §3.4 to
// IncidentBook.ObserveHazard). Wired in C0: IncidentBook.Sources += Breach.Feed (App/Wiring.cs). C0: nothing.
namespace CrewWorkPriorities
{
    /// <summary>The breach incident's source (2.22.4 §3.4): every hull with a known open outer gap, once a second.</summary>
    internal static class Breach
    {
        /// <summary>
        /// Once a second (IncidentBook.Tick, only while &lt;IncidentFixes breach&gt; is on): each hull's breach signals to the
        /// book. C0: nothing.
        /// </summary>
        public static void Feed(double now)
        {
        }
    }
}
