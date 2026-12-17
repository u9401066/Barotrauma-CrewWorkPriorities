// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (A4, <ShipFixes airalert>, decision D7). Called by P1's
// 維生 adapter's Report stage.
// TODO(P4): the sub alert's air and lethal-pressure items, only for rooms the crew knows (ShipLedger.Known); the radio only
// for life-critical and sinking items (D7); this cell's honest answer.
namespace CrewWorkPriorities
{
    /// <summary>Air and pressure on the sub alert (2.22.0 A4; stub until P4).</summary>
    internal static partial class SubAlert
    {
        /// <summary>The 維生 domain's Report cell (stub until P4: not covered).</summary>
        internal static Stage AirReport(ReportContext c) => Stage.NotCovered("空氣和水壓的通報：2.22.0 P4 還沒合併");
    }
}