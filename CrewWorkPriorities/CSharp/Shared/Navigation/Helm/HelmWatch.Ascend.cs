// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (A2, decision D2; <ShipFixes ascend ascendat ascendflood>).
// Called by P1's 航行 adapter's Respond stage.
// TODO(P4): the ascend itself (the autopilot's position target above the sub, the hand-back to a player, the radio lines,
// Actuate.May/Wrote around every helm write) and this cell's honest answer.
namespace CrewWorkPriorities
{
    /// <summary>The helm's ascend when the sub sinks and nobody human steers (2.22.0 A2; stub until P4).</summary>
    internal static partial class HelmWatch
    {
        /// <summary>The 航行 domain's Respond cell (stub until P4: not covered).</summary>
        internal static Stage AscendStage(RespondContext c) => Stage.NotCovered("上浮：2.22.0 P4 還沒合併");
    }
}