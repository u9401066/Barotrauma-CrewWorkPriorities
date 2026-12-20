// contract 2.22.4 C0 (SPEC-2.22.4 §3.3, §4.2). Owner after fan-out: K2 (ShipModeRules.Next; the struct's fields are frozen,
// append only). C0 adds EnemyFighting and Quiet to the spec's surface: the two after-battle gates (AmmoStock, MedicalCrafting)
// run while the combat flag still holds, so the mode-based Calm would never let them run (see Quiet). Pure.
// 2.22.4 K2: Next (priority, settle, docking); the fields appended after EnemyFighting carry the 2.22.3 answers for the
// shadow comparison ("[CWP 船況] 與舊旗標不一致") and the words of what raised the mode (WithOld).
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
        /// <summary>A fire aboard one of our subs: a fire incident open (Detected..Working) there, or the 2.22.3 sub-fire flag (2.22.4 review: never the joined station's).</summary>
        public readonly bool FireOpen;
        /// <summary>A breach incident is open (Detected..Working) with no declared reason nobody is sent (2.22.4 review: a deferred hole is left out).</summary>
        public readonly bool BreachOpen;
        /// <summary>The departure recall (HomeScope.Recall).</summary>
        public readonly bool Recall;
        /// <summary>C0 addition: an enemy-vessel incident is in Detected..Working (IncidentBook.Calm's own term; Quiet reads it).</summary>
        public readonly bool EnemyFighting;

        /// <summary>2.22.4 K2: the 2.22.3 radio crisis (InCombat, Boarded, or Speech.Unsettled's terms), for the shadow comparison.</summary>
        public readonly bool OldCrisis;
        /// <summary>2.22.4 K2: the 2.22.3 HomeScope.NeedsHands answer, for the shadow comparison.</summary>
        public readonly bool OldNeedsHands;
        /// <summary>2.22.4 K2: the 2.22.3 after-battle gate (IncidentBook.Calm), for the shadow comparison.</summary>
        public readonly bool OldQuiet;
        /// <summary>2.22.4 K2: what holds the highest signal, in words ("敵船交戰中"; "" when nothing), for the journal line.</summary>
        public readonly string Why;

        /// <summary>2.22.10 (C0, SPEC-2.22.10 §3.6): no combat flag (WorldState.Holds(Cond.Peace): not WorldState.InCombat).</summary>
        public readonly bool Peace;
        /// <summary>2.22.10 (C0, §3.6): hostiles aboard (WorldState.Boarded).</summary>
        public readonly bool Boarded;
        /// <summary>2.22.10 (C0, §3.6): damage control is on (DamageControl.Active).</summary>
        public readonly bool DamageActive;
        /// <summary>2.22.10 (C0, §3.6): the fire team is on (FireFighting.Active).</summary>
        public readonly bool FireActive;
        /// <summary>2.22.10 (C0, §3.6; Gunnery.Rotation's term): damage control at level 2 or more (DamageControl.Level &gt;= 2).</summary>
        public readonly bool DamageHigh;
        /// <summary>2.22.10 (C0, §3.6; MedicalCrafting.AfterBattle's term): an enemy vessel incident is Contained, Recovered or Closed.</summary>
        public readonly bool EnemyHeld;

        /// <summary>The signals (the spec's ten, then EnemyFighting).</summary>
        public ShipSignals(bool docked, bool threat, bool engaged, bool flooding, bool abandon, bool deadLetter,
                           bool enemyOpen, bool fireOpen, bool breachOpen, bool recall, bool enemyFighting = false)
            : this(docked, threat, engaged, flooding, abandon, deadLetter, enemyOpen, fireOpen, breachOpen, recall, enemyFighting, false, false, true, "",
                  true, false, false, false, false, false)
        {
        }

        /// <summary>Every field (WithOld's and WithGates' copy).</summary>
        private ShipSignals(bool docked, bool threat, bool engaged, bool flooding, bool abandon, bool deadLetter, bool enemyOpen,
            bool fireOpen, bool breachOpen, bool recall, bool enemyFighting, bool oldCrisis, bool oldNeedsHands, bool oldQuiet, string why,
            bool peace, bool boarded, bool damageActive, bool fireActive, bool damageHigh, bool enemyHeld)
        {
            Peace = peace;
            Boarded = boarded;
            DamageActive = damageActive;
            FireActive = fireActive;
            DamageHigh = damageHigh;
            EnemyHeld = enemyHeld;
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
            OldCrisis = oldCrisis;
            OldNeedsHands = oldNeedsHands;
            OldQuiet = oldQuiet;
            Why = why ?? "";
        }

        /// <summary>2.22.4 K2: the same signals with the 2.22.3 answers and the words of what holds the mode.</summary>
        public ShipSignals WithOld(bool oldCrisis, bool oldNeedsHands, bool oldQuiet, string why) =>
            new ShipSignals(Docked, Threat, Engaged, Flooding, Abandon, DeadLetter, EnemyOpen, FireOpen, BreachOpen, Recall, EnemyFighting,
                oldCrisis, oldNeedsHands, oldQuiet, why, Peace, Boarded, DamageActive, FireActive, DamageHigh, EnemyHeld);

        /// <summary>
        /// 2.22.10 (C0, SPEC-2.22.10 §3.6): the same signals with the old flags the private crisis predicates read, so
        /// ShipModeRules.Gate can reproduce each of them exactly (App/ShipSignalSource.cs reads them; lint R29 keeps them there).
        /// </summary>
        public ShipSignals WithGates(bool peace, bool boarded, bool damageActive, bool fireActive, bool damageHigh, bool enemyHeld) =>
            new ShipSignals(Docked, Threat, Engaged, Flooding, Abandon, DeadLetter, EnemyOpen, FireOpen, BreachOpen, Recall, EnemyFighting,
                OldCrisis, OldNeedsHands, OldQuiet, Why, peace, boarded, damageActive, fireActive, damageHigh, enemyHeld);
    }

    /// <summary>The ship mode's rules (L0, §3.3): the event of a tick and the answers its readers use. Pure.</summary>
    internal static partial class ShipModeRules
    {
        /// <summary>
        /// The event of this tick in mode <paramref name="now"/> (null: none), keeping in <paramref name="quietSince"/> since
        /// when the signals have called for a lower mode (NaN: they don't; the caller sets NaN again when the mode changes).
        /// A higher mode (priority Abandon &gt; Flooding &gt; Combat &gt; Alert &gt; Docked/Cruising) is entered at once;
        /// docking and undocking at once; a lower one only after the signals have asked for it for Hysteresis.ShipSettle
        /// seconds (no double hold: InCombat, Boarded and DamageControl.Active already hold by themselves; APPROX A20).
        /// </summary>
        public static ShipModeEvent? Next(in ShipSignals s, ShipModeState now, ref double quietSince, double t)
        {
            var target = Target(s);
            if (target == now)
            {
                quietSince = double.NaN;
                return null;
            }
            int up = Rank(target), at = Rank(now);
            if (up > at)
            {
                quietSince = double.NaN;
                return Into(target);
            }
            if (up == at)
            {
                quietSince = double.NaN;
                return target == ShipModeState.Docked ? ShipModeEvent.DockedIn : ShipModeEvent.Undocked;
            }
            if (double.IsNaN(quietSince) || quietSince > t) { quietSince = t; }
            if (t - quietSince < Hysteresis.ShipSettle) { return null; }
            if (target == ShipModeState.Docked) { return now == ShipModeState.Alert ? ShipModeEvent.DockedIn : ShipModeEvent.Settled; }
            return target == ShipModeState.Cruising ? ShipModeEvent.Settled : Into(target);
        }

        /// <summary>The mode the signals call for now, by priority (Abandon, Flooding, Combat, Alert, Docked, Cruising).</summary>
        public static ShipModeState Target(in ShipSignals s) =>
            s.Abandon ? ShipModeState.Abandon
            : s.Flooding ? ShipModeState.Flooding
            : s.Engaged ? ShipModeState.Combat
            : s.Threat ? ShipModeState.Alert
            : s.Docked ? ShipModeState.Docked
            : ShipModeState.Cruising;

        /// <summary>A mode's priority (Docked and Cruising share the lowest).</summary>
        private static int Rank(ShipModeState m) => m switch
        {
            ShipModeState.Abandon => 4,
            ShipModeState.Flooding => 3,
            ShipModeState.Combat => 2,
            ShipModeState.Alert => 1,
            _ => 0,
        };

        /// <summary>The event that enters a raised mode (Settled for the lowest).</summary>
        private static ShipModeEvent Into(ShipModeState m) => m switch
        {
            ShipModeState.Abandon => ShipModeEvent.AbandonCall,
            ShipModeState.Flooding => ShipModeEvent.FloodCrisis,
            ShipModeState.Combat => ShipModeEvent.Engaged,
            ShipModeState.Alert => ShipModeEvent.ThreatSeen,
            ShipModeState.Docked => ShipModeEvent.DockedIn,
            _ => ShipModeEvent.Settled,
        };

        /// <summary>A mode of the crisis: Combat, Flooding or Abandon.</summary>
        private static bool Hard(ShipModeState m) => m == ShipModeState.Combat || m == ShipModeState.Flooding || m == ShipModeState.Abandon;

        /// <summary>Crisis (§3.3; D7's radio rules): a hard mode, an enemy vessel Detected..Recovered, or a dead letter open.</summary>
        public static bool Crisis(ShipModeState m, in ShipSignals s) => Hard(m) || s.EnemyOpen || s.DeadLetter;

        /// <summary>Station hands (§3.3): a hard mode, Alert with a sub fire or an undeferred breach open, or the departure recall.</summary>
        public static bool NeedsHands(ShipModeState m, in ShipSignals s) =>
            Hard(m) || (m == ShipModeState.Alert && (s.FireOpen || s.BreachOpen)) || s.Recall;

        /// <summary>Calm (§3.3): docked or cruising, and no incident of any kind open, no dead letter.</summary>
        public static bool Calm(ShipModeState m, in ShipSignals s) =>
            (m == ShipModeState.Docked || m == ShipModeState.Cruising) && !s.EnemyOpen && !s.FireOpen && !s.BreachOpen && !s.DeadLetter;

        /// <summary>
        /// C0 addition, the after-battle gate: IncidentBook.Calm() widened (no enemy vessel Detected..Working, no sub fire or
        /// undeferred breach open, no dead letter) and not flooding or abandoning. Not mode-based on purpose: the after-battle
        /// gates exist to run while the combat flag still holds (an enemy vessel contained nearby keeps the mode in Combat).
        /// </summary>
        public static bool Quiet(ShipModeState m, in ShipSignals s) =>
            m != ShipModeState.Flooding && m != ShipModeState.Abandon && !s.EnemyFighting && !s.FireOpen && !s.BreachOpen && !s.DeadLetter;
    }
}
