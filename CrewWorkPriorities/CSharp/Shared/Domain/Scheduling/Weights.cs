// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §8), filled by K2 (values, the per-kind d, the names appended after C0).
// Pure. Deviation from §8, by necessity: "static readonly fields that Override writes" can't hold on .NET Core (a static
// readonly field can't be written after its type is initialised) and lint R13 forbids mutable statics in Domain. So the
// weights are one immutable instance: the game uses Weights.Default, the replay runner passes Default.Override(...) copies.
// Lint R24: Override is called only under tools/replay/.
// 2.22.7 C0 (SPEC-2.22.7 §3.1, §3.2, §3.6, §3.7): the ledger's default rates and reserve lives, the ledger and wave-2 job caps,
// the storage free share (counts are floats like every weight, so Override can write them; readers round).
using System;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Every weight of the cost model by name (2.22.2 §8), with its unit and default. Every value is APPROX (A1–A10) unless
    /// its note says otherwise. The cell, the risk and the stakes read them from the instance they are given.
    /// </summary>
    internal sealed class Weights
    {
        /// <summary>The weights the game uses.</summary>
        public static readonly Weights Default = new Weights();

        /// <summary>q of a Life offer with a clock (A2).</summary>
        public readonly float LifeQ = 1f;
        /// <summary>A Ship offer's share of everyone aboard when its publisher states no stake (A2).</summary>
        public readonly float ShipDefaultShare = 0.25f;
        /// <summary>m: the success ramp ends at (1 − m)·T (A1).</summary>
        public readonly float ClockMargin = 0.15f;
        /// <summary>P when the clock is already past but the target is not lost (A1).</summary>
        public readonly float PastClockChance = 0.3f;
        /// <summary>H of the Life layer, seconds ("now against 20 s later").</summary>
        public readonly float LaterByLife = 20f;
        /// <summary>H of the Ship layer, seconds.</summary>
        public readonly float LaterByShip = 30f;
        /// <summary>Lives below which a Life/Ship gain counts as none (the offer competes in Rest).</summary>
        public readonly float LayerEpsilon = 1e-4f;
        /// <summary>κ_L: lives per second of arrival time in the Life and Ship layers.</summary>
        public readonly float TimeLives = 1e-4f;
        /// <summary>A draft's floor bid in the Life and Ship layers, lives.</summary>
        public readonly float FloorLives = 1e-3f;
        /// <summary>Points per life inside the Rest layer.</summary>
        public readonly float PointsPerLife = 1000f;
        /// <summary>κ of the Rest layer, points per second (as today).</summary>
        public readonly float Kappa = 0.1f;
        /// <summary>Life class cap on the rescuer's risk (user decision, ROE R11/R12).</summary>
        public readonly float RiskCapLife = 0.2f;
        /// <summary>Life and Ship cap as a share of the savable lives (user decision: at most half).</summary>
        public readonly float RoeShare = 0.5f;
        /// <summary>Cap for Station and below, property and salvage (user decision).</summary>
        public readonly float RiskCapProperty = 0.01f;
        /// <summary>Seconds of breath without suit oxygen (scaled by the bot's oxygen).</summary>
        public readonly float BreathSeconds = 20f;
        /// <summary>Hull oxygen percent under which the low-air term applies.</summary>
        public readonly float LowOxygen = 30f;
        /// <summary>Seconds of low air for the full low-air death chance.</summary>
        public readonly float LowOxygenSeconds = 60f;
        /// <summary>The death chance of a full low-air exposure.</summary>
        public readonly float LowOxygenDeath = 0.5f;
        /// <summary>
        /// Burn (vitality points) per pixel of fire width per second of exposure. Vanilla burns sqrt(min(500, size)) per second
        /// spread over the limbs (FireSource.DamageCharacters, Barotrauma/BarotraumaShared/SharedSource/Map/FireSource.cs @
        /// v1.15.40.0): about 14/s at size 200 and 22/s at 500; this linear form is the APPROX (A4).
        /// </summary>
        public readonly float BurnPerSize = 0.05f;
        /// <summary>The death chance of a room with a known hostile, full exposure.</summary>
        public readonly float HostileRoom = 0.15f;
        /// <summary>Factor when the bot is armed.</summary>
        public readonly float ArmedFactor = 0.5f;
        /// <summary>Factor when the bot wears armour.</summary>
        public readonly float ArmourFactor = 0.7f;
        /// <summary>Seconds with a hostile for the full hostile chance.</summary>
        public readonly float HostileExposure = 20f;
        /// <summary>An outside leg in a lane whose shot is held (playerguard, turretlane).</summary>
        public readonly float LaneGuarded = 0.01f;
        /// <summary>An outside leg in an unguarded lane.</summary>
        public readonly float LaneUnguarded = 0.5f;
        /// <summary>Lives of the only conscious medical skill holder.</summary>
        public readonly float SoleSkillMedical = 0.5f;
        /// <summary>Lives of the only conscious mechanical skill holder.</summary>
        public readonly float SoleSkillMechanical = 0.2f;
        /// <summary>Lives of the only conscious electrical skill holder.</summary>
        public readonly float SoleSkillElectrical = 0.2f;
        /// <summary>Lives of the only conscious helm skill holder.</summary>
        public readonly float SoleSkillHelm = 0.1f;
        /// <summary>The skill level from which someone counts as a holder.</summary>
        public readonly float SkillHolder = 50f;
        /// <summary>Casualties per minute in combat (the sole caregiver's absence).</summary>
        public readonly float CasualtyRateCombat = 0.05f;
        /// <summary>Casualties per minute otherwise.</summary>
        public readonly float CasualtyRateCalm = 0.005f;
        /// <summary>The death chance of an untreated casualty.</summary>
        public readonly float UntreatedDeath = 0.3f;
        /// <summary>Lives per unit of welding fuel below its reserve.</summary>
        public readonly float ReserveLivesWeldFuel = 0.02f;
        /// <summary>The ship-loss share of a crush or sink clock.</summary>
        public readonly float ShipLossShareSink = 1f;
        /// <summary>
        /// Lives per person aboard of a device outage that has no named weight below (A3). The named ones: power
        /// (<see cref="DeviceLivesPower"/>), meltdown (<see cref="DeviceLivesMeltdown"/>), pumps (<see cref="DeviceLivesPumps"/>);
        /// K4 maps DamageControl.ThreatKind onto them (an air clock counts the people in its rooms instead).
        /// </summary>
        public readonly float DeviceLives = 0.05f;
        /// <summary>Marginal value of the first hand of a team column.</summary>
        public readonly float HandShare1 = 1f;
        /// <summary>Of the second hand.</summary>
        public readonly float HandShare2 = 0.5f;
        /// <summary>Of the third hand.</summary>
        public readonly float HandShare3 = 0.25f;
        /// <summary>d of an unstated offer of a kind without its own d below (<see cref="WorkOf"/>), seconds.</summary>
        public readonly float DefaultWork = 10f;
        /// <summary>Seconds per closed door on a path.</summary>
        public readonly float DoorSeconds = 1.5f;
        /// <summary>Seconds of the pump start of a pump duty.</summary>
        public readonly float PumpStart = 5f;

        // 2.22.2 K2: names added after C0 (appended, none renamed). Every value APPROX unless its note says otherwise.
        /// <summary>Lives per person aboard of the batteries running flat (A3).</summary>
        public readonly float DeviceLivesPower = 0.1f;
        /// <summary>Lives per person aboard of a reactor meltdown (A3).</summary>
        public readonly float DeviceLivesMeltdown = 0.5f;
        /// <summary>Lives per person aboard of the pumps stopping (A3).</summary>
        public readonly float DeviceLivesPumps = 0.1f;
        /// <summary>d of treating a patient, seconds (A2).</summary>
        public readonly float WorkTreat = 30f;
        /// <summary>d of carrying someone to care, seconds (A2).</summary>
        public readonly float WorkCarry = 30f;
        /// <summary>
        /// d of the CPR runner's errand, seconds (A2). 0: the runner's τ (Resuscitation.HelpCost) is already the whole run
        /// to the rescuer with the life-saver, and the hand-over is immediate (2.22.2 review fix: 20 s on top counted the
        /// delivery twice and made the run look too late).
        /// </summary>
        public readonly float WorkHelp = 0f;
        /// <summary>d of covering someone, seconds (A2).</summary>
        public readonly float WorkCover = 30f;
        /// <summary>d of a boarding party's or an extraction's work, seconds (A13; K3 states its own).</summary>
        public readonly float WorkBoarding = 30f;
        /// <summary>d of a fire team's work, seconds (A2).</summary>
        public readonly float WorkFireTeam = 30f;
        /// <summary>d of a damage-control duty without a stated stake, seconds (A2).</summary>
        public readonly float WorkDuty = 20f;
        /// <summary>d of closing a door, seconds (A2).</summary>
        public readonly float WorkDoor = 5f;
        /// <summary>2.25.0: an idle bot walks this far for a chore at most, seconds (IdleWalk).</summary>
        public readonly float IdleWalkMax = 180f;
        /// <summary>2.25.0: the share of a chore's worth that an idle bot's walk leaves at least (halved at IdleWalkMax).</summary>
        public readonly float IdleWalkShare = 0.1f;
        /// <summary>Seconds a holder whose own cell went blocked keeps its column (Block.Held for others; §22 fix 2).</summary>
        public readonly float HolderGrace = 5f;
        /// <summary>Rest-layer points of "keep station for the party": the helm while a player is in another vessel or an outpost (§22 fix 3).</summary>
        public readonly float HelmPartyValue = 60f;
        /// <summary>q per able hostile near a boarding player (K3's boarding stake, A13).</summary>
        public readonly float BoardThreat = 0.3f;
        /// <summary>Rest-layer points added to the ammo jobs after a battle (K4, §23.1).</summary>
        public readonly float PostBattlePoints = 50f;
        /// <summary>Welding fuel: below this many tanks aboard the stock term C counts (§4.4; 2.22.2 welding fuel only).</summary>
        public readonly float ReserveWeldFuelTanks = 2f;
        /// <summary>Ledger units of one welding fuel tank (its condition points).</summary>
        public readonly float WeldFuelPerTank = 100f;
        /// <summary>Vitality per second a non-lethal radiation hazard covering a room gives (the fire formula's dose; A4).</summary>
        public readonly float RadiationRate = 2f;
        /// <summary>The lowest vitality share the 1 / max(share, floor) factor of fire, radiation and hostiles uses (§4.4).</summary>
        public readonly float VitalityFloor = 0.2f;
        /// <summary>Water percent of a room from which the drowning term counts (§4.4: 95 %).</summary>
        public readonly float FullRoom = 95f;
        /// <summary>
        /// 2.22.3 (C0; K3, SPEC §3.9): expected lives per person in the dry part of the ship if a flooding compartment's boundary
        /// door stays open (the pressure door job's Ship stake: FloodSpreadShare × people + DeviceLives) (APPROX A15).
        /// </summary>
        public readonly float FloodSpreadShare = 0.05f;

        /// <summary>
        /// 2.22.4 (§3.7, &lt;BoardFixes poststakes&gt;, K4): in Combat mode a manned gun's Ship stake is this share of the people
        /// aboard (a gun not fired is lives risked by every hit that lands) (APPROX A23).
        /// </summary>
        public readonly float PostShareGun = 0.15f;

        /// <summary>
        /// 2.22.4 (§3.7, &lt;BoardFixes poststakes&gt;, K4): in Combat mode the helm's Ship stake is this share of the people
        /// aboard (nobody steering out of the fight) (APPROX A23).
        /// </summary>
        public readonly float PostShareHelm = 0.2f;

        /// <summary>2.22.5 (C0, SPEC-2.22.5 §3.2): Rest-layer points a pending recovery item adds to the publisher it raises (RecoveryBook.Points).</summary>
        public readonly float RecoveryPoints = 30f;
        /// <summary>
        /// 2.22.5 (C0, §3.1; K1): a monster's threat weight near a water charge is BoardThreat × min(WaterMonsterCap,
        /// CombatStrength / WaterMonsterScale): a Crawler (100) weighs as one armed human (APPROX A34; Ref R48, R49).
        /// </summary>
        public readonly float WaterMonsterScale = 100f;
        /// <summary>2.22.5 (C0, §3.1; K1): the cap of one monster's threat weight, in armed humans (APPROX A34).</summary>
        public readonly float WaterMonsterCap = 3f;
        /// <summary>2.22.5 (C0, §3.1 W3; K1): one human hostile's outside danger, between a Crawler (0.02) and a Hammerhead (0.1) on vanilla's /5000 scale (APPROX A31; Ref R48).</summary>
        public readonly float WaterHumanDanger = 0.05f;
        /// <summary>2.22.5 (C0, §3.1 W3; K1): world pixels within which a cached threat adds to the outside hostile term at a route node (15 m).</summary>
        public readonly float HostileReach = 1500f;
        /// <summary>2.22.5 (C0, §3.4; K4): a Ship-layer survey's S per person aboard (APPROX A32).</summary>
        public readonly float SurveyShare = 0.02f;
        /// <summary>2.22.5 (C0, §3.4; K4): a Ship-layer survey's q (APPROX A32).</summary>
        public readonly float SurveyQ = 0.3f;
        /// <summary>2.22.5 (C0, §3.4; K4): a Ship-layer survey's clock, seconds (APPROX A32).</summary>
        public readonly float SurveyClock = 120f;
        /// <summary>2.22.6 (C0, SPEC-2.22.6 §3.2; K1): q of a death forecast from the vitality trend alone (APPROX A41).</summary>
        public readonly float CareTrendQ = 0.7f;
        /// <summary>2.22.6 (C0, §3.2; K1): q of an acute Neurotrauma sign with no forecast (APPROX A42).</summary>
        public readonly float CareAcuteQ = 0.5f;
        /// <summary>2.22.6 (C0, §3.2; K1): the clock of an acute Neurotrauma sign with no forecast, seconds (APPROX A42).</summary>
        public readonly float CareAcuteClock = 60f;
        /// <summary>2.22.6 (C0, §3.2; K1): the floor of one use's success chance in the Treat appraisal (APPROX A43).</summary>
        public readonly float CareSkillFloor = 0.25f;
        /// <summary>2.22.6 (C0, §3.1 B9; K1): Rest points of a deferred definitive treatment with no clock, in calm (APPROX A45).</summary>
        public readonly float CareFollowUpPoints = 30f;
        /// <summary>2.22.6 (C0, §3.7 D4; K4): the share of a life a crisis craft of the missing remedy is worth (APPROX A47).</summary>
        public readonly float CraftShare = 0.5f;
        /// <summary>2.22.6 (C0, §3.5; K4): Rest points of a blood bank draw, in calm only (D-6.12).</summary>
        public readonly float BloodDrawPoints = 20f;
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.1, APPROX A-7.4; K1): oxygen tanks used per hour at sea without a history.</summary>
        public readonly float StockRateO2Tanks = 1f;
        /// <summary>2.22.7 (C0, A-7.4; K1): welding fuel tanks used per hour at sea without a history.</summary>
        public readonly float StockRateWeldFuel = 0.5f;
        /// <summary>2.22.7 (C0, A-7.4; K1): extinguishers used per hour at sea without a history.</summary>
        public readonly float StockRateExtinguish = 0.2f;
        /// <summary>2.22.7 (C0, §3.2, APPROX A-7.13; K1): lives a ledger job prevents per missing suit below the crew count.</summary>
        public readonly float ReserveLivesSuits = 0.05f;
        /// <summary>2.22.7 (C0, A-7.13; K1): lives per missing oxygen tank below one per crew member.</summary>
        public readonly float ReserveLivesO2Tanks = 0.02f;
        /// <summary>2.22.7 (C0, A-7.13; K1): lives per missing unit of every other row.</summary>
        public readonly float ReserveLivesOther = 0.005f;
        /// <summary>2.22.7 (C0, §3.2; K1): units one ledger job carries or makes at most (a trip).</summary>
        public readonly float LedgerUnitsPerJob = 2f;
        /// <summary>2.22.7 (C0, §3.2; K1): live ledger jobs per row at most.</summary>
        public readonly float LedgerJobsPerRow = 3f;
        /// <summary>2.22.7 (C0, §3.2, §11; K1): live ledger jobs on the board at most.</summary>
        public readonly float LedgerJobsMax = 8f;
        /// <summary>2.22.7 (C0, §3.7, §11; K2 enforces it in BoardJobs.Publish for the wave-2 sources): live jobs per source at most.</summary>
        public readonly float MaxLivePerSource = 8f;
        /// <summary>2.22.7 (C0, §3.7, §11; K2): live jobs of the wave-2 sources together at most.</summary>
        public readonly float Wave2MaxLive = 48f;
        /// <summary>2.22.7 (C0, §3.6, APPROX A-7.10; K2): a storage zone is full below this share of free slots.</summary>
        public readonly float StorageFreeShare = 0.1f;
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.1, APPROX A-8.1; K1): the weight of the people in the rooms the fire reaches within its clock, beside the burning room's.</summary>
        public readonly float FireNeighbourShare = 0.5f;
        /// <summary>2.22.8 (C0, A-8.1; K1): the weight of the ship's fire spread share (a share of everyone aboard).</summary>
        public readonly float FireSpreadLives = 1f;
        /// <summary>2.22.8 (C0, A-8.1, V4; K1): fire growth in pixels of width per second for the fire's clock (vanilla FireSource, about 20 px/s).</summary>
        public readonly float FireGrowth = 20f;
        /// <summary>2.22.8 (C0, §3.8, APPROX A-8.7; K3): the device lives of a starved important load when no air or flood clock runs (= DeviceLivesPower).</summary>
        public readonly float PowerFeedLives = 0.1f;
        /// <summary>2.22.8 (C0, §3.8, APPROX A-8.8; K3): the multiple of a battery's recharge draw the reactor's headroom must cover before a charge job (1 = the draw itself).</summary>
        public readonly float BatteryHeadroomMargin = 1f;
        /// <summary>2.22.8 (C0, §3.8, D-8.11; K3): the expected lives of one battery charge job (Rest class, a small property stake).</summary>
        public readonly float BatteryChargeLives = 0.005f;

        /// <summary>d of a kind whose publisher states no stake (§4.2 "DefaultWork per kind"; <see cref="DefaultWork"/> otherwise).</summary>
        public float WorkOf(WorkKind kind) => kind switch
        {
            WorkKind.Treat => WorkTreat,
            WorkKind.Carry => WorkCarry,
            WorkKind.Help => WorkHelp,
            WorkKind.Cover => WorkCover,
            WorkKind.Boarding or WorkKind.Extract => WorkBoarding,
            WorkKind.FireTeam => WorkFireTeam,
            WorkKind.DamageDuty => WorkDuty,
            WorkKind.DoorJob => WorkDoor,
            _ => DefaultWork,
        };

        /// <summary>H of a layer, seconds ("now against H later"; the Rest layer has none).</summary>
        public float LaterBy(Layer layer) => layer == Layer.Life ? LaterByLife : layer == Layer.Ship ? LaterByShip : 0f;

        /// <summary>The marginal share of slot <paramref name="slot"/> (0-based) of a team column (§5 HandShare).</summary>
        public float HandShare(int slot) => slot <= 0 ? HandShare1 : slot == 1 ? HandShare2 : HandShare3;

        /// <summary>The defaults.</summary>
        private Weights() { }

        /// <summary>
        /// A copy with one weight set (the replay runner's -Weights file). Lint R24: called only under tools/replay/. Throws
        /// for an unknown name, so a typo in a weights file is an error, not a silent default.
        /// </summary>
        public Weights Override(string name, float value)
        {
            var field = typeof(Weights).GetField(name ?? "", BindingFlags.Public | BindingFlags.Instance);
            if (field == null || field.FieldType != typeof(float)) { throw new ArgumentException($"no weight named {name}"); }
            var copy = (Weights)MemberwiseClone();
            field.SetValue(copy, value);
            return copy;
        }
    }
}
