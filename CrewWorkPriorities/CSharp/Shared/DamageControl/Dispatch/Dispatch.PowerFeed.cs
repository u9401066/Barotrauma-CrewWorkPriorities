// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P1, §4.3); body K3. App/Wiring calls PublishPowerFeed once a second in the board
// phase (its own try and perf slot) under <ShipFixes powerfeed>: per starved important load (StarvedTick's diagnosis) the
// response by cause: BrokenLink a PowerFeed duty on the blocker (one key per blocker, the Device key wins), RelayOpen a
// question to the players (no write), SourceDown and Overload to the reactor's owner, NoSource/Unknown a report. C0: nothing.
namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed, acting on starved loads.</summary>
    internal static partial class Dispatch
    {
        /// <summary>Publishes the PowerFeed duties of this second (hot path: no LINQ, no allocation). C0 stub: nothing.</summary>
        internal static void PublishPowerFeed(double now)
        {
        }
    }
}
