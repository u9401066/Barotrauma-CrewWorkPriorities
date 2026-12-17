// contract 2.22.0 (base commit). Owner after fan-out: P4 behaviour (design §3.3, <CareFixes casualtymachine casualtysettle
// casualtymargin>). Called by P1's 醫療 adapter's Recover stage.
// TODO(P4): the casualty machine (its spec in Domain/Machines, a Tracked run per bot, both paths with hysteresis) and this
// cell's honest answer.
namespace CrewWorkPriorities
{
    /// <summary>The casualty retreat as a tracked state machine (2.22.0; stub until P4).</summary>
    internal static partial class Casualty
    {
        /// <summary>The 醫療 domain's Recover cell (stub until P4: not covered).</summary>
        internal static Stage RecoverStage(RecoverContext c) => Stage.NotCovered("傷兵狀態機：2.22.0 P4 還沒合併");
    }
}