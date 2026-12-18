// contract 2.22.6 C0 (SPEC-2.22.6 §3.4, §4.3; the spec's Medical/Plan/Casualty.Feed.cs is here: every part of Casualty lives in
// Medical/Casualty). Owner after fan-out: K1 (the HazardSignals of §3.4 from each Life plan, once a second, into
// IncidentBook.ObserveHazard(IncidentKind.Casualty, patient ID, …) while <CareFixes careplan> is on; its Perf.Own("傷患事故")).
// Wiring (C0, integrator): IncidentBook.Sources += Casualty.Feed (App/Wiring.cs), after the breach and fire feeds. Hot path
// (tools/hotpaths.txt): no LINQ, no lambda, no allocation. C0: reports nothing, so no casualty run begins.
namespace CrewWorkPriorities
{
    /// <summary>The casualty incident's feed (2.22.6 §3.4, C4): one hazard-table run per patient whose care is a life.</summary>
    internal static partial class Casualty
    {
        /// <summary>Once a second from the incident book's sources: each Life plan's signals (Present, Assigned, OnSite, Contained, Recovered, Deferred). C0: none.</summary>
        internal static void Feed(double now)
        {
        }
    }
}
