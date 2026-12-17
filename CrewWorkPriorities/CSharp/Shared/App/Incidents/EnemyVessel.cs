// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.3). Owner after fan-out: K3 (the sources, EnemyVessel.Signals.cs, the
// reactions). Wiring (integrator) connects IncidentBook.Sources to Feed; the signature is frozen.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The enemy vessel as an incident (2.22.2 §19.3): every enemy sub within range is reported to the incident book once a
    /// second with its signals (able turrets, able hostiles, who is assigned, who is down on it). C0 stub: reports nothing.
    /// </summary>
    internal static class EnemyVessel
    {
        /// <summary>Once a second (IncidentBook.Tick): reports every enemy sub's signals with IncidentBook.Observe. C0 stub: none.</summary>
        public static void Feed(double now) { }
    }
}
