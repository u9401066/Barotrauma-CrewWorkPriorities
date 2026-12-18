// contract 2.22.4 C0 (SPEC-2.22.4 §3.3, §4.2). Owner after fan-out: K2 (ShipModeRules.Next; the struct's fields are frozen,
// append only). C0 adds EnemyFighting and Quiet to the spec's surface: the two after-battle gates (AmmoStock, MedicalCrafting)
// run while the combat flag still holds, so the mode-based Calm would never let them run (see Quiet). Pure.
namespace CrewWorkPriorities
{
    /// <summary>One second's signals for the ship's mode (L0), read by App/ShipSignalSource.cs (K2) from the game.</summary>
    internal readonly struct ShipSignals
    {
        /// <summary>Docked to an outpost.</summary>
        public readonly bool Docked;
        /// <summary>A threat is seen (an enemy vessel Detected/Unstaffed, a monster in sonar range, a known fire or breach).</summary>
        public readonly bool Threat;
        /// <summary>WorldState.InCombat or Boarded, or an enemy vessel Assigned/Working.</summary>
        public readonly bool Engaged;
        /// <summary>DamageControl.Level at crisis, or SealGuard.SinkingNow.</summary>
        public readonly bool Flooding;
        /// <summary>The whole ship is abandoned (2.22.3 has no such call: false).</summary>
        public readonly bool Abandon;
        /// <summary>A Life or Ship dead letter is open (WorkBoard.DeadLetterOpen).</summary>
        public readonly bool DeadLetter;
        /// <summary>An enemy-vessel incident is in Detected..Recovered (Crisis reads it).</summary>
        public readonly bool EnemyOpen;
        /// <summary>A fire incident is open (Detected..Working).</summary>
        public readonly bool FireOpen;
        /// <summary>A breach incident is open (Detected..Working).</summary>
        public readonly bool BreachOpen;
        /// <summary>The departure recall (HomeScope.Recall).</summary>
        public readonly bool Recall;
        /// <summary>C0 addition: an enemy-vessel incident is in Detected..Working (IncidentBook.Calm's own term; Quiet reads it).</summary>
        public readonly bool EnemyFighting;

        /// <summary>The signals (the spec's ten, then EnemyFighting).</summary>
        public ShipSignals(bool docked, bool threat, bool engaged, bool flooding, bool abandon, bool deadLetter,
                           bool enemyOpen, bool fireOpen, bool breachOpen, bool recall, bool enemyFighting = false)
        {
            Docked = docked;
            Threat = threat;
            Engaged = engaged;
            Flooding = flooding;
            Abandon = abandon;
            DeadLetter = deadLetter;
            EnemyOpen = enemyOpen;
            FireOpen = fireOpen;
            BreachOpen = breachOpen;
            Recall = recall;
            EnemyFighting = enemyFighting;
        }
    }

    /// <summary>The ship mode's rules (L0, §3.3): the event of a tick and the answers its readers use. Pure.</summary>
    internal static class ShipModeRules
    {
        /// <summary>
        /// The event of this tick in mode <paramref name="now"/> (null: none), keeping in <paramref name="quietSince"/> since
        /// when the current mode's own signal has been false (the settle, Hysteresis.ShipSettle). C0: no event (K2 writes the
        /// priority Abandon &gt; Flooding &gt; Combat &gt; Alert, DockedIn/Undocked, and the step-down after the settle).
        /// </summary>
        public static ShipModeEvent? Next(in ShipSignals s, ShipModeState now, ref double quietSince, double t) => null;

        /// <summary>A mode of the crisis: Combat, Flooding or Abandon.</summary>
        private static bool Hard(ShipModeState m) => m == ShipModeState.Combat || m == ShipModeState.Flooding || m == ShipModeState.Abandon;

        /// <summary>Crisis (§3.3; D7's radio rules): a hard mode, an enemy vessel Detected..Recovered, or a dead letter open.</summary>
        public static bool Crisis(ShipModeState m, in ShipSignals s) => Hard(m) || s.EnemyOpen || s.DeadLetter;

        /// <summary>Station hands (§3.3): a hard mode, Alert with a fire or breach open, or the departure recall.</summary>
        public static bool NeedsHands(ShipModeState m, in ShipSignals s) =>
            Hard(m) || (m == ShipModeState.Alert && (s.FireOpen || s.BreachOpen)) || s.Recall;

        /// <summary>Calm (§3.3): docked or cruising, and no incident of any kind open, no dead letter.</summary>
        public static bool Calm(ShipModeState m, in ShipSignals s) =>
            (m == ShipModeState.Docked || m == ShipModeState.Cruising) && !s.EnemyOpen && !s.FireOpen && !s.BreachOpen && !s.DeadLetter;

        /// <summary>
        /// C0 addition, the after-battle gate: IncidentBook.Calm() widened to every kind (no enemy vessel Detected..Working, no
        /// fire or breach open, no dead letter) and not flooding or abandoning. Not mode-based on purpose: the after-battle
        /// gates exist to run while the combat flag still holds (an enemy vessel contained nearby keeps the mode in Combat).
        /// </summary>
        public static bool Quiet(ShipModeState m, in ShipSignals s) =>
            m != ShipModeState.Flooding && m != ShipModeState.Abandon && !s.EnemyFighting && !s.FireOpen && !s.BreachOpen && !s.DeadLetter;
    }
}
