// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (the reads). Wired in C0: ShipMode.Signals = Read.
// Lint R29: the old ship flags (WorldState.InCombat, WorldState.Boarded, DamageControl.Active, FireFighting.Active) are read
// for the ship mode here and nowhere new.
namespace CrewWorkPriorities
{
    /// <summary>The ship mode's signals (2.22.4 §3.1), read from the features once a second (App: it may read every layer).</summary>
    internal static class ShipSignalSource
    {
        /// <summary>
        /// This second's ship signals: docking, threats, combat, flooding, the sinking line, open fire and breach incidents,
        /// a Life/Ship dead letter. C0: all false (the mode is not live).
        /// </summary>
        public static ShipSignals Read() => default;
    }
}
