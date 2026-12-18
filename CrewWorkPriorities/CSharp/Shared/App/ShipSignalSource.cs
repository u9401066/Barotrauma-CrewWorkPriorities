// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (the reads). Wired in C0: ShipMode.Signals = Read.
// Lint R29: the old ship flags (WorldState.InCombat, WorldState.Boarded, DamageControl.Active, FireFighting.Active) are read
// for the ship mode here and nowhere new.
// 2.22.4 K2: the reads (§3.3). APPROX: "a monster in sonar range" is the gunnery's battle alarm (Gunnery.AlarmOn: a fight, a
// boss, or a fresh lead the watch turns to); a fire or breach is open when its incident is (K3) or, whatever the incidents
// say, when the 2.22.3 flags say so (FireFighting.Active, DamageControl.Breaches), so the mode is never calmer than them.
// 2.22.3 has no whole-ship abandon call (evacuation is per bot, SuitRun.Evac): Abandon is fed false and its edge stays.
namespace CrewWorkPriorities
{
    /// <summary>The ship mode's signals (2.22.4 §3.1), read from the features once a second (App: it may read every layer).</summary>
    internal static class ShipSignalSource
    {
        /// <summary>An enemy vessel detected and nobody on it yet (a threat).</summary>
        private static readonly IncidentState[] EnemySeen = { IncidentState.Detected, IncidentState.Unstaffed };
        /// <summary>An enemy vessel someone is on, or fighting (combat).</summary>
        private static readonly IncidentState[] EnemyEngaged = { IncidentState.Assigned, IncidentState.Working };
        /// <summary>An enemy vessel in a fight or about to be (IncidentBook.Calm's own term).</summary>
        private static readonly IncidentState[] EnemyFighting = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };
        /// <summary>An enemy vessel detected up to held off (the radio's crisis, §3.3).</summary>
        private static readonly IncidentState[] EnemyOpen = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working, IncidentState.Contained, IncidentState.Recovered };
        /// <summary>An enemy vessel held off or steady (Speech.Unsettled's 2.22.3 term).</summary>
        private static readonly IncidentState[] EnemyHeld = { IncidentState.Contained, IncidentState.Recovered };
        /// <summary>A fire or breach incident not yet contained.</summary>
        private static readonly IncidentState[] HazardOpen = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };

        /// <summary>Game seconds the combat sources (InCombat, Boarded, an enemy vessel Assigned/Working) last held (the live check's Combat test).</summary>
        internal static double EngagedSeenAt { get; private set; } = double.NegativeInfinity;

        /// <summary>
        /// This second's ship signals: docking at an outpost or our station, threats, combat, flooding, the sinking line, open
        /// fire and breach incidents, a Life/Ship dead letter, the recall; with the 2.22.3 answers for the shadow comparison.
        /// </summary>
        public static ShipSignals Read()
        {
            bool combat = WorldState.InCombat, boarded = WorldState.Boarded;
            bool enemySeen = IncidentBook.Any(IncidentKind.EnemyVessel, EnemySeen);
            bool enemyEngaged = IncidentBook.Any(IncidentKind.EnemyVessel, EnemyEngaged);
            bool enemyFighting = enemySeen || enemyEngaged;
            bool enemyOpen = IncidentBook.Any(IncidentKind.EnemyVessel, EnemyOpen);
            bool fire = IncidentBook.Any(IncidentKind.Fire, HazardOpen) || FireFighting.Active;
            bool breach = IncidentBook.Any(IncidentKind.Breach, HazardOpen) || DamageControl.Breaches > 0;
            bool sinking = SealGuard.SinkingNow;
            bool flooding = DamageControl.Level >= 2 || sinking;
            bool engaged = combat || boarded || enemyEngaged;
            bool alarm = Gunnery.AlarmOn;
            bool threat = alarm || enemySeen || fire || breach;
            bool docked = WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome);
            bool deadLetter = WorkBoard.DeadLetterOpen();
            bool recall = HomeScope.Recall;
            if (engaged) { EngagedSeenAt = Barotrauma.Timing.TotalTime; }
            // The 2.22.3 answers (Speech.Crisis's flags and Wiring's Unsettled, HomeScope.SubNeedsHands, the after-battle gate).
            bool oldCrisis = combat || boarded || (Speech.Unsettled?.Invoke() ?? (sinking || !IncidentBook.Calm() || IncidentBook.Any(IncidentKind.EnemyVessel, EnemyHeld)));
            bool oldHands = HomeScope.NeedsHands(DamageControl.Level, boarded, WorldState.Intruders.Count, FireFighting.Active, recall);
            bool oldQuiet = IncidentBook.Calm();
            string why = flooding ? (sinking ? "船在下沉" : "損管危機")
                : engaged ? (boarded ? "敵人登艦" : combat ? "交戰中" : "敵船交戰中")
                : threat ? (enemySeen ? "發現敵船" : fire ? "船上著火" : breach ? "船殼破洞" : "威脅接近")
                : docked ? "靠港" : "";
            return new ShipSignals(docked, threat, engaged, flooding, false, deadLetter, enemyOpen, fire, breach, recall, enemyFighting)
                .WithOld(oldCrisis, oldHands, oldQuiet, why);
        }
    }
}
