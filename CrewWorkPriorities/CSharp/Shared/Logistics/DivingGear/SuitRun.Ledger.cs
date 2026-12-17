// contract 2.22.0 (base commit). Owner after fan-out: P2 ledger. Called by P1's 維生 adapter's Detect stage.
// TODO(P2): the lethal-pressure forecast of the rooms the crew knows are flooding (SuitRun.Lethal), as Pressure countdowns
// with their basis, without computing anything new.
namespace CrewWorkPriorities
{
    /// <summary>The suit run's lethal-pressure forecast into the ship's ledger (2.22.0 M1; stub until P2).</summary>
    internal static partial class SuitRun
    {
        /// <summary>One Pressure countdown per room with a forecast; returns how many it wrote (stub: none until P2).</summary>
        internal static int LedgerPressure(DetectContext c) => 0;
    }
}