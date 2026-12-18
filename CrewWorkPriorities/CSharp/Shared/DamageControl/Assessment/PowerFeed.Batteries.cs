// contract 2.22.8 C0 (SPEC-2.22.8 §3.8 P2, D-8.11, APPROX A-8.8, §4.3); body K3. Battery charge jobs: one BoardJob per fixed
// battery below the stock ledger's Battery target (ErrandSource.BatteryCharge 40, Rest class), executor vanilla
// AIObjectiveOperateItem(battery, "charge"), only with reactor headroom (Weights.BatteryHeadroomMargin), no live Overload
// cause and no player touch in the last 10 minutes (PlayerTouch). App/BoardKinds adds Batteries to BoardJobs.Sources.
// C0: nothing (the Battery row stays Announce).
namespace CrewWorkPriorities
{
    /// <summary>2.22.8 (K3): PowerFeed's battery charging (&lt;ShipFixes powerfeed&gt;).</summary>
    internal static partial class PowerFeed
    {
        /// <summary>Publishes this second's battery charge jobs (a BoardJobs source). C0 stub: nothing.</summary>
        internal static void Batteries(double now)
        {
        }
    }
}
