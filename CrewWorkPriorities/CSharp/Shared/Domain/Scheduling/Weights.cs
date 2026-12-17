// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §8). Owner after fan-out: K2 (fills and tunes the values; adds names at the end).
// Pure. Deviation from §8, by necessity: "static readonly fields that Override writes" can't hold on .NET Core (a static
// readonly field can't be written after its type is initialised) and lint R13 forbids mutable statics in Domain. So the
// weights are one immutable instance: the game uses Weights.Default, the replay runner passes Default.Override(...) copies.
// Lint R24: Override is called only under tools/replay/.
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
        /// <summary>Burn per fire size per second against vitality (K2 sets the default; 0 until then).</summary>
        public readonly float BurnPerSize = 0f;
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
        /// <summary>Lives per person aboard of a device outage (K2/K4 set per threat; 0 until then).</summary>
        public readonly float DeviceLives = 0f;
        /// <summary>Marginal value of the first hand of a team column.</summary>
        public readonly float HandShare1 = 1f;
        /// <summary>Of the second hand.</summary>
        public readonly float HandShare2 = 0.5f;
        /// <summary>Of the third hand.</summary>
        public readonly float HandShare3 = 0.25f;
        /// <summary>d of an unstated offer, seconds (K2 may split it per kind; one value until then).</summary>
        public readonly float DefaultWork = 10f;
        /// <summary>Seconds per closed door on a path.</summary>
        public readonly float DoorSeconds = 1.5f;
        /// <summary>Seconds of the pump start of a pump duty.</summary>
        public readonly float PumpStart = 5f;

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
