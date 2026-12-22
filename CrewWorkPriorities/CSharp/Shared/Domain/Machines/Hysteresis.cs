// contract 2.22.4 C0 (SPEC-2.22.4 §4.1). Owner after fan-out: K2 (K3 reads Breach/Fire). Pure: constants only. The only
// place with machine numbers besides CasualtyMachine and the existing named consts (inspect rule CWP101, K2). The APPROX
// numbers follow 2.22.3's A19 (the spec's A19-A23 are A20-A24 here: 2.22.3 took A19 for the doorway wait).
// Idea only (no code copied): hysteresis, the Schmitt trigger and switch debouncing (Ref R45): a signal must hold for a dwell
// before a state changes back.
namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.22.4 machines' dwells, settle time, ceilings and timeouts (SPEC-2.22.4 §3.2-§3.5), named once so the machine
    /// specs and their checker read the same numbers.
    /// </summary>
    internal static class Hysteresis
    {
        /// <summary>APPROX A20: seconds a ship-mode signal must stay false before the mode steps down (its sources already hold).</summary>
        public const float ShipSettle = 5f;
        /// <summary>APPROX A20: Alert's I2 ceiling (seconds) for a stuck signal, then Cruising.</summary>
        public const float AlertCeiling = 900f;
        /// <summary>APPROX A20: Combat's ceiling, then Alert.</summary>
        public const float CombatCeiling = 1800f;
        /// <summary>APPROX A20: Flooding's ceiling, then Alert.</summary>
        public const float FloodingCeiling = 1800f;
        /// <summary>APPROX A20: Abandon's ceiling, then Flooding.</summary>
        public const float AbandonCeiling = 300f;

        /// <summary>APPROX A21: a bot stays Working at least this long before a non-preempting event moves it.</summary>
        public const float BotWorkingDwell = 2f;
        /// <summary>APPROX A21: dwell of PlayerOrdered.</summary>
        public const float BotOrderedDwell = 2f;
        /// <summary>APPROX A21: dwell of Reflex.</summary>
        public const float BotReflexDwell = 3f;
        /// <summary>APPROX A21: dwell of OffDuty.</summary>
        public const float BotOffDutyDwell = 10f;
        /// <summary>APPROX A21: dwell of Outside.</summary>
        public const float BotOutsideDwell = 5f;
        /// <summary>APPROX A21: dwell of AtOutpost.</summary>
        public const float BotOutpostDwell = 5f;
        /// <summary>Working's I2 horizon (Watched, seconds).</summary>
        public const float BotWorkingHorizon = 3600f;
        /// <summary>Reflex's timeout, then Free (the tick derives the state again from the signals).</summary>
        public const float BotReflexTimeout = 60f;
        /// <summary>OffDuty's timeout, then Free (derived again from the signals).</summary>
        public const float BotOffDutyTimeout = 900f;
        /// <summary>Outside's I2 horizon (Watched).</summary>
        public const float BotOutsideHorizon = 1800f;

        /// <summary>The seconds of a hazard incident's states (Breach, Fire; §3.4).</summary>
        internal readonly struct HazardTimes
        {
            /// <summary>Detected's timeout, then Unstaffed.</summary>
            public readonly float Detected;
            /// <summary>Unstaffed's I2 horizon (Watched).</summary>
            public readonly float Unstaffed;
            /// <summary>Assigned's I2 horizon (Watched).</summary>
            public readonly float Assigned;
            /// <summary>Working's I2 horizon (Watched).</summary>
            public readonly float Working;
            /// <summary>Contained's timeout, then Recovered.</summary>
            public readonly float Contained;
            /// <summary>Recovered's timeout, then Closed.</summary>
            public readonly float Recovered;
            /// <summary>Closed's timeout, then Retired.</summary>
            public readonly float Closed;

            /// <summary>The seven times, in state order.</summary>
            public HazardTimes(float detected, float unstaffed, float assigned, float working, float contained, float recovered, float closed)
            {
                Detected = detected;
                Unstaffed = unstaffed;
                Assigned = assigned;
                Working = working;
                Contained = contained;
                Recovered = recovered;
                Closed = closed;
            }
        }

        /// <summary>APPROX A22: the breach incident's times (2.22.3's damage-control timers).</summary>
        public static readonly HazardTimes Breach = new HazardTimes(30f, 300f, 150f, 600f, 180f, 600f, 10f);
        /// <summary>APPROX A22: the fire incident's times.</summary>
        public static readonly HazardTimes Fire = new HazardTimes(15f, 120f, 90f, 300f, 30f, 60f, 10f);

        /// <summary>
        /// 2.22.4 review (machines-8): the enemy vessel's Working (a fight) I2 horizon (Watched, seconds): a long battle is
        /// possible, one of half an hour is stuck.
        /// </summary>
        public const float EnemyWorkingHorizon = 1800f;
        /// <summary>2.22.4 (§4, §3.1 rule 5; recheck r2a-6): an enemy vessel assigned this long without a fight is watched (I2), not moved.</summary>
        public const float EnemyAssignedHorizon = 600f;
        /// <summary>2.22.4 (§4; recheck r2a-6): contained (no turret able to fire, hostiles left) this long is watched (I2).</summary>
        public const float EnemyContainedHorizon = 900f;
        /// <summary>2.22.4 (§4; recheck r2a-6): recovered and not yet cleared this long is watched (I2).</summary>
        public const float EnemyRecoveredHorizon = 900f;

        /// <summary>The lease mirror's Travelling horizon (Watched, seconds).</summary>
        public const float LeaseTravelHorizon = 150f;
        /// <summary>The lease mirror's Parked horizon (Watched).</summary>
        public const float LeaseParkedHorizon = 660f;
        /// <summary>The lease mirror's Relieving horizon (Watched).</summary>
        public const float LeaseRelievingHorizon = 90f;

        /// <summary>
        /// 2.22.5 (C0, SPEC-2.22.5 §3.2, D-5.7): a recovery checklist's Armed (等事故穩定) I2 horizon (Watched, seconds): the
        /// incident it waits for has its own horizons, so half an hour of waiting is stuck.
        /// </summary>
        public const float RecoveryArmHorizon = 1800f;
        /// <summary>2.22.5 (C0, §3.2): Running stays at least this long before AllDone (Hold preempts it).</summary>
        public const float RecoveryRunDwell = 3f;
        /// <summary>2.22.5 (C0, §3.2, D-5.20): Overdue's grace, then Retired with one Problem line ("逾時放棄").</summary>
        public const float RecoveryOverdueGrace = 600f;
        /// <summary>2.22.5 (C0, §3.2): Complete lingers this long (the line is said), then Retired.</summary>
        public const float RecoveryLinger = 5f;
        /// <summary>2.22.5 (C0, §3.4): a clue stays Offered at least this long before Withdraw moves it back.</summary>
        public const float ClueOfferedDwell = 2f;

        /// <summary>2.22.5 (C0; confirmed by K3 against ReactorFuel.Warden*: the pickup is a walk, NoRodFor 15 s watches it): Stage's I2 horizon (Watched).</summary>
        public const float WardenStageHorizon = 600f;
        /// <summary>2.22.5 (C0; K3: leash 10–120 s and margin 5–60 s, so a recall walk takes minutes at most): Recall's I2 horizon.</summary>
        public const float WardenRecallHorizon = 300f;
        /// <summary>2.22.5 (C0; K3: about leash + margin at the planned burn, longer only when the burn drops): Hold's I2 horizon (waiting at the reactor for the swap point).</summary>
        public const float WardenHoldHorizon = 900f;
        /// <summary>2.22.5 (C0; K3: the reactor fuel decides within its 1 s tick): Swapped's I2 horizon. Near has none: it is the warden mirror's Ground state (D10).</summary>
        public const float WardenSwappedHorizon = 60f;

        /// <summary>
        /// 2.22.6 (C0, SPEC-2.22.6 §3.4, APPROX A46): the casualty incident's times: 5 s without anyone on a life is worth a
        /// line; Unstaffed and Assigned watched 60 s; Working 900 s (long Neurotrauma care, surgery); then 30 / 30 / 5 s.
        /// </summary>
        public static readonly HazardTimes Casualty = new HazardTimes(5f, 60f, 60f, 900f, 30f, 30f, 5f);
        /// <summary>2.22.6 (C0, §3.6): the outside rescue run's Going (出艙) I2 horizon (Watched, seconds).</summary>
        public const float RescueGoing = 180f;
        /// <summary>2.22.6 (C0, §3.6): the run's Retry (換路) timeout, then Going again by the other way.</summary>
        public const float RescueRetry = 20f;
        /// <summary>2.22.6 (C0, §3.6): the run's Bringing (帶回) I2 horizon (Watched, seconds).</summary>
        public const float RescueBringing = 240f;
        /// <summary>2.22.6 (C0, §3.6, D-6.10): retries (another exit, or an approach from outside) before the run gives up (NoWay).</summary>
        public const int RescueRetries = 2;

        /// <summary>
        /// 2.22.7 (C0, SPEC-2.22.7 §3.9 rule 4, D-7.14; K3): seconds without a known able hostile at or near a salvage site before
        /// it is clear again (a predicate with hysteresis, not a machine; a new sighting stops the site at once).
        /// </summary>
        public const float SalvageClear = 30f;
        /// <summary>2.22.7 (C0, §3.9 rule 5; K3): seconds our main sub must have moved less than 2 m/s before a site may be salvaged.</summary>
        public const float SubStill = 30f;

        /// <summary>
        /// 2.22.8 (C0, SPEC-2.22.8 §3.7, K3): seconds the reactor owner's mode must hold before it changes back (a rule with a
        /// dwell, not a tracked machine, D-8.27).
        /// </summary>
        public const float OwnerHold = 10f;
        /// <summary>2.22.8 (C0, §3.4, K2): seconds a door press or interact stays matched to a following SetState (the source trace).</summary>
        public const float DoorTouchTrace = 1f;

        /// <summary>2.22.10 (C0, SPEC-2.22.10 §3.3; K3): seconds the departure's safety check may take before Ready (出港檢查).</summary>
        public const float DepartureChecking = 15f;
        /// <summary>2.22.10 (C0, §3.3, APPROX A-10.6): default &lt;Departure recallwait&gt;: seconds a recall waits before naming who is not back.</summary>
        public const float DepartureRecallWait = 90f;

        /// <summary>2.23.0 (K2): seconds without a known enemy before the station's alarm steps down (they hop between rooms, as Boarded's 10 s).</summary>
        public const float StationSettle = 10f;
        /// <summary>2.23.0 (K2, APPROX A-23.21): seconds without an enemy coming or attacking outside before the station's alert steps down (one that circles comes and goes).</summary>
        public const float StationAlertSettle = 30f;
        /// <summary>2.23.0 (K2, APPROX A-23.21): the station's alert at most (s): an enemy that hasn't attacked by then is ignored until it does.</summary>
        public const float StationAlertCeiling = 180f;
        /// <summary>2.23.0 (K2, APPROX A-23.22): seconds the station's chores wait at most for the wounded, the fires and the leaks after an attack.</summary>
        public const float StationClearCeiling = 120f;
    }
}
