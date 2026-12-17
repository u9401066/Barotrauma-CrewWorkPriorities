// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (A4, <ShipFixes airneed>). Called by P1's 維生 adapter's
// Respond stage. Dispatch has a string property named Stage: the type is written global::CrewWorkPriorities.Stage here.
// TODO(P4): a Life need when a known air countdown runs and an oxygen generator is without power or broken (ItemScan's
// OxygenGenerator bucket), taken by the dispatch's air duty; this cell's honest answer.
namespace CrewWorkPriorities
{
    /// <summary>The air need the dispatch's air duty takes (2.22.0 A4; stub until P4).</summary>
    internal static partial class Dispatch
    {
        /// <summary>The 維生 domain's Respond cell (stub until P4: what exists today, the suit run, is P1's note).</summary>
        internal static global::CrewWorkPriorities.Stage AirRespond(RespondContext c) => global::CrewWorkPriorities.Stage.NotCovered("空氣需求：2.22.0 P4 還沒合併");
    }
}