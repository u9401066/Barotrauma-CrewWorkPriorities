// contract 2.22.4 C0 (SPEC-2.22.4 §3.3, §4.3). Owner after fan-out: K2 (the tracked run, Tick, the derived answers, the
// shadow comparison "[CWP 船況] 與舊旗標不一致", the round line). C0 is inert: Live is false, so every reader keeps its old
// expression (App/Wiring.cs switches on Live) and Tick does nothing. Board layer: names no feature (the signals come from
// App through Signals).
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The whole ship's mode (L0, 2.22.4 §3.3): one tracked run of <see cref="ShipModeMachine"/>, stepped once a second from
    /// <see cref="Signals"/> (App/ShipSignalSource.cs), and the three answers its readers use instead of the old flags:
    /// <see cref="Crisis"/> (the radio's D7 mode), <see cref="NeedsHands"/> (the station's hands) and <see cref="Calm"/>.
    /// </summary>
    internal static class ShipMode
    {
        /// <summary>The signals of this second (App/Wiring.cs: ShipSignalSource.Read; null: no source, nothing moves).</summary>
        public static Func<ShipSignals> Signals;

        /// <summary>The ship's mode now (Cruising until the machine runs).</summary>
        public static ShipModeState Mode { get; private set; } = ShipModeState.Cruising;

        /// <summary>
        /// The readers use the mode's answers (&lt;MachineFixes shipmode&gt; on and the machine implemented); false: the old
        /// flags, and the mode is only logged and compared. C0: false (K2 makes it Fixes.MachineShipMode.On).
        /// </summary>
        public static bool Live => false;

        /// <summary>Crisis for the radio (D7): Combat, Flooding or Abandon, an enemy vessel Detected..Recovered, or a dead letter.</summary>
        public static bool Crisis => false;

        /// <summary>The sub needs its hands (the station gate): a hard mode, Alert with a fire or breach open, or the recall.</summary>
        public static bool NeedsHands => false;

        /// <summary>Calm: docked or cruising with no incident open and no dead letter.</summary>
        public static bool Calm => true;

        /// <summary>C0 addition: the after-battle gate (ShipModeRules.Quiet; AmmoStock and MedicalCrafting, K2).</summary>
        public static bool Quiet => true;

        /// <summary>Once a second (the world chain's phase 4, after the incident book): steps the mode from the signals. C0: nothing.</summary>
        public static void Tick()
        {
        }

        /// <summary>The module: its round reset.</summary>
        internal static Module Register() => new Module("全船狀態")
        {
            Reset = Reset,
        };

        /// <summary>Round start: back to Cruising.</summary>
        private static void Reset() => Mode = ShipModeState.Cruising;
    }
}
