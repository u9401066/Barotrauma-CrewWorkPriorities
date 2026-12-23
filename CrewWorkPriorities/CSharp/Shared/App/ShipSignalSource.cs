// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (the reads). Wired in C0: ShipMode.Signals = Read.
// Lint R29: the old ship flags (WorldState.InCombat, WorldState.Boarded, DamageControl.Active, FireFighting.Active) are read
// for the ship mode here and nowhere new.
// 2.22.4 K2: the reads (§3.3). APPROX: "a monster in sonar range" is the gunnery's battle alarm (Gunnery.AlarmOn: a fight, a
// boss, or a fresh lead the watch turns to); a known fire or breach is a threat when its incident is open (K3) or, whatever
// the incidents say, when the 2.22.3 flags say so (FireFighting.Active, DamageControl.Breaches), so the mode is never calmer
// than them. 2.22.4 review (machines-1/-3, experience-4/-7): what the readers act on is narrower than the threat: FireOpen is
// a fire aboard the sub only (2.22.3's FireFighting.Active meaning: a fire in our joined station never takes the station's
// hands), BreachOpen only a breach incident with no declared reason (a ballast hole left to vanilla, no welding fuel, a
// player welding it: Deferred), so a deferred hole neither stops the station work nor the after-battle restock.
// 2.22.3 has no whole-ship abandon call (evacuation is per bot, SuitRun.Evac): Abandon is fed false and its edge stays.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The ship mode's signals (2.22.4 §3.1), read from the features once a second (App: it may read every layer).</summary>
    internal static partial class ShipSignalSource
    {
        /// <summary>An enemy vessel detected and nobody on it yet (a threat).</summary>
        private static readonly IncidentState[] EnemySeen = { IncidentState.Detected, IncidentState.Unstaffed };
        /// <summary>An enemy vessel someone is on, or fighting (combat).</summary>
        private static readonly IncidentState[] EnemyEngaged = { IncidentState.Assigned, IncidentState.Working };
        /// <summary>An enemy vessel in a fight or about to be (the 2.22.3 calm's own term).</summary>
        private static readonly IncidentState[] EnemyFighting = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };
        /// <summary>An enemy vessel detected up to held off (the radio's crisis, §3.3).</summary>
        private static readonly IncidentState[] EnemyOpen = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working, IncidentState.Contained, IncidentState.Recovered };
        /// <summary>An enemy vessel held off or steady (Speech.Unsettled's 2.22.3 term).</summary>
        private static readonly IncidentState[] EnemyHeld = { IncidentState.Contained, IncidentState.Recovered };
        /// <summary>2.22.10 (C0, SPEC-2.22.10 §3.6): an enemy vessel held off, steady or closed (MedicalCrafting.AfterBattle's term).</summary>
        private static readonly IncidentState[] EnemyAfter = { IncidentState.Contained, IncidentState.Recovered, IncidentState.Closed };
        /// <summary>A fire or breach incident not yet contained.</summary>
        private static readonly IncidentState[] HazardOpen = { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working };

        /// <summary>Scratch: the live runs of one hazard kind (reused, no allocation per second).</summary>
        private static readonly List<(int Key, IncidentState State)> runs = new List<(int, IncidentState)>();

        /// <summary>Game seconds the combat sources (InCombat, Boarded, an enemy vessel Assigned/Working) last held (the live check's Combat test).</summary>
        internal static double EngagedSeenAt { get => Mine.EngagedSeenAt; private set => Mine.EngagedSeenAt = value; }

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
            // The threat: any known fire at home or breach (incident or flag); what needs hands: a sub fire, an undeferred breach.
            bool fireKnown = IncidentBook.Any(IncidentKind.Fire, HazardOpen) || FireFighting.Active;
            bool breachKnown = IncidentBook.Any(IncidentKind.Breach, HazardOpen) || DamageControl.Breaches > 0;
            bool fire = FireFighting.Active || SubFireOpen();
            bool breach = BreachUndeferred();
            bool sinking = SealGuard.SinkingNow;
            bool flooding = DamageControl.Level >= 2 || sinking;
            bool engaged = combat || boarded || enemyEngaged;
            bool alarm = Gunnery.AlarmOn;
            bool threat = alarm || enemySeen || fireKnown || breachKnown;
            bool docked = WorldState.Docked && (WorldState.AtOutpost || WorldState.AtHome);
            bool deadLetter = WorkBoard.DeadLetterOpen();
            bool recall = HomeScope.Recall;
            if (engaged) { EngagedSeenAt = GameClock.Now; }
            // The 2.22.3 answers (the radio's old flags and Wiring's Unsettled, HomeScope.SubNeedsHands, the after-battle gate).
            // 2.22.10 (K1 merge, NOTES-K1 §1.4, R39): the 2.22.3 calm inlined (IncidentBook.Calm is gone): no enemy vessel open,
            // no dead letter.
            bool oldQuiet = !IncidentBook.Open(IncidentKind.EnemyVessel) && !deadLetter;
            bool oldCrisis = combat || boarded || (Speech.Unsettled?.Invoke() ?? (sinking || !oldQuiet || IncidentBook.Any(IncidentKind.EnemyVessel, EnemyHeld)));
            bool oldHands = HomeScope.NeedsHands(DamageControl.Level, boarded, WorldState.Intruders.Count, FireFighting.Active, recall);
            string why = flooding ? (sinking ? "船在下沉" : "損管危機")
                : engaged ? (boarded ? "敵人登艦" : combat ? "交戰中" : "敵船交戰中")
                : threat ? (enemySeen ? "發現敵船" : fire ? "船上著火" : fireKnown ? "基地著火" : breachKnown ? "船殼破洞" : "威脅接近")
                : docked ? "靠港" : "";
            // 2.22.10 (C0, §3.6): the old flags the private crisis predicates read, for ShipMode.Gate (ShipModeRules.Gate).
            return new ShipSignals(docked, threat, engaged, flooding, false, deadLetter, enemyOpen, fire, breach, recall, enemyFighting)
                .WithOld(oldCrisis, oldHands, oldQuiet, why)
                .WithGates(WorldState.Holds(Cond.Peace), boarded, DamageControl.Active, FireFighting.Active, DamageControl.Level >= 2,
                    IncidentBook.Any(IncidentKind.EnemyVessel, EnemyAfter));
        }

        /// <summary>2.22.10 review (cleanup-3): the radio's crisis while the ship mode is not live (its tick faulted): the
        /// 2.22.3 flags, in combat or boarded (Speech.ShipCrisis, App/Wiring.cs); here because lint R29 keeps them in this file.</summary>
        internal static bool FlagCrisis() => WorldState.InCombat || WorldState.Boarded;

        /// <summary>
        /// 2.22.10 recheck 2 (r2b-1): a ship gate while the ship mode is not live (ShipMode.FlagGate, App/Wiring.cs), from the
        /// flags each gate's site read at 7186a72 (ShipModeRules.Gate names them). The after-battle term of MedicalCraft and the
        /// Ledger's Cruising/Docked need the mode, so without it they ask for peace (conservative: no chores in a fight). Calm
        /// is 2.22.9's CarePlan fallback, the radio's crisis flags, with no damage team or fire team at work. No allocation.
        /// </summary>
        internal static bool FlagGate(ShipGate g)
        {
            bool peace = WorldState.Holds(Cond.Peace), boarded = WorldState.Boarded, damage = DamageControl.Active;
            return g switch
            {
                ShipGate.Chores => peace && !boarded && !damage,
                ShipGate.ChoresNoBoarding => peace && !damage,
                ShipGate.MedicalCraft => peace && !damage && !FireFighting.Active && !boarded,
                ShipGate.Sidearm => peace && !damage && !boarded,
                ShipGate.GunRotation => !WorldState.InCombat && DamageControl.Level < 2 && !boarded,
                ShipGate.Ledger => peace && !boarded && !damage && !FireFighting.Active,
                ShipGate.Calm => !FlagCrisis() && !(Speech.Unsettled?.Invoke() ?? false) && !damage && !FireFighting.Active,
                _ => false,
            };
        }

        /// <summary>
        /// 2.22.5 (C0, SPEC-2.22.5 §3.2 "Quiet", D-5.16): recovery may run: the ship mode is Cruising, Alert or Docked while it
        /// is live (&lt;MachineFixes shipmode&gt;, ticked within 3 s); otherwise the old flags (no combat, no flooding, no sub
        /// fire). RecoveryBook.Quiet (App/Wiring.cs); here because lint R29 keeps the old flags in this file.
        /// </summary>
        internal static bool RecoveryQuiet() => ShipMode.Live
            ? ShipMode.Mode == ShipModeState.Cruising || ShipMode.Mode == ShipModeState.Alert || ShipMode.Mode == ShipModeState.Docked
            : !WorldState.InCombat && !DamageControl.Flooding && !FireFighting.Active;

        /// <summary>
        /// 2.22.6 (SPEC-2.22.6 P7, §3.5; NOTES-K3 §2.1): the ship part of the ward round's busy test (null: calm). While the
        /// ship mode is live: ShipMode.Calm. Otherwise the old flags in their 2.22.5 order (Rounds.Busy's first four words).
        /// 2.26.0: a round <paramref name="underWay"/> is held only by a fight, flooding, an evacuation, boarders, damage control
        /// or a fire aboard, not by a threat in sight (play 12-23: 3 of 13 seen in four minutes, 54 seconds of them at work).
        /// Rounds.Unrest (App/Wiring.cs); here because lint R29 allows the old flags only in this file.
        /// </summary>
        internal static string RoundsUnrest(bool underWay)
        {
            if (ShipMode.Live)
            {
                if (ShipMode.Calm) { return null; }
                if (!underWay || ShipMode.Mode is ShipModeState.Combat or ShipModeState.Flooding or ShipModeState.Abandon) { return "船上不平靜"; }
            }
            return WorldState.InCombat ? "戰鬥中" : WorldState.Boarded ? "有敵人登艦" : DamageControl.Active ? "損管中" : FireFighting.Active ? "船上失火" : null;
        }

        /// <summary>A fire incident is open (Detected..Working) in a room of one of our subs (not the joined station).</summary>
        private static bool SubFireOpen()
        {
            runs.Clear();
            IncidentBook.Of(IncidentKind.Fire, runs);
            foreach (var (key, state) in runs)
            {
                if (Array.IndexOf(HazardOpen, state) < 0) { continue; }
                var hull = Leases.HullOf(key);
                if (hull != null && WorldState.IsCrewSub(hull.Submarine)) { return true; }
            }
            return false;
        }

        /// <summary>A breach incident is open (Detected..Working) with no declared reason nobody is sent (IncidentBook.Deferred).</summary>
        private static bool BreachUndeferred()
        {
            runs.Clear();
            IncidentBook.Of(IncidentKind.Breach, runs);
            foreach (var (key, state) in runs)
            {
                if (Array.IndexOf(HazardOpen, state) >= 0 && IncidentBook.Deferred(IncidentKind.Breach, key) == null) { return true; }
            }
            return false;
        }
    }
}
