// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.1, D-8.27). Owner after fan-out: K3 (the reactor's single owner) fills Mode; the
// shapes of ReactorMode, ReactorReading and OwnerState are frozen (fields may be added at the end, none renamed). Pure: BCL
// only, no game type, the time is a field.
namespace CrewWorkPriorities
{
    /// <summary>What the reactor's one owner does now (2.22.8 §3.7): pure rules with a dwell, not a tracked machine (D-8.27).</summary>
    internal enum ReactorMode : byte
    {
        /// <summary>Watch the fuel (AIObjectiveFuelWatch, the 2.21.0 warden).</summary>
        Ward = 0,
        /// <summary>Overheating: bring the temperature down (vanilla operate, Override false).</summary>
        Cool,
        /// <summary>No power, or the source is down: power it up (vanilla operate, Override false).</summary>
        PowerUp,
        /// <summary>A rod is spent, or the early swap in danger fires: swap it.</summary>
        Swap,
        /// <summary>On manual with no player as its last user and nothing else to do: back to automatic (also the Overload answer).</summary>
        Auto,
        /// <summary>The meltdown blast is coming: leave (AIObjectiveLeaveBlast).</summary>
        Leave,
    }

    /// <summary>
    /// One reactor as the owner's rules see it (2.22.8 §3.7), read once a second by ReactorOwner (K3) from the reactor, the
    /// damage-control need, the meltdown model and the starved-load causes. Plain values only.
    /// </summary>
    internal readonly struct ReactorReading
    {
        /// <summary>Temperature (vanilla's 0-100 scale).</summary>
        public readonly float Temperature;
        /// <summary>Fission rate now.</summary>
        public readonly float Fission;
        /// <summary>Target fission rate.</summary>
        public readonly float Target;
        /// <summary>Automatic temperature control is on.</summary>
        public readonly bool AutoTemp;
        /// <summary>A player was the last user (vanilla's LastUserWasPlayer).</summary>
        public readonly bool LastUserWasPlayer;
        /// <summary>Fuel left in the reactor (vanilla's AvailableFuel).</summary>
        public readonly float FuelLeft;
        /// <summary>Spent rods still in the reactor.</summary>
        public readonly int RodsSpent;
        /// <summary>Damage control's need: overheating (known to the crew).</summary>
        public readonly bool Overheat;
        /// <summary>Damage control's need: no power (or PowerFeed's SourceDown cause).</summary>
        public readonly bool NoPower;
        /// <summary>PowerFeed's Overload cause is live on a load this reactor feeds.</summary>
        public readonly bool Overload;
        /// <summary>The early swap in danger fires (ReactorFuel's rule, kept as written).</summary>
        public readonly bool EarlySwap;
        /// <summary>Seconds until the meltdown blast (Meltdown's model; +∞ when none is coming).</summary>
        public readonly float MeltdownSeconds;
        /// <summary>Spare output (max output − load, kW; A-8.8).</summary>
        public readonly float Headroom;

        /// <summary>Builds a reading.</summary>
        public ReactorReading(float temperature, float fission, float target, bool autoTemp, bool lastUserWasPlayer, float fuelLeft,
            int rodsSpent, bool overheat, bool noPower, bool overload, bool earlySwap, float meltdownSeconds, float headroom)
        {
            Temperature = temperature;
            Fission = fission;
            Target = target;
            AutoTemp = autoTemp;
            LastUserWasPlayer = lastUserWasPlayer;
            FuelLeft = fuelLeft;
            RodsSpent = rodsSpent;
            Overheat = overheat;
            NoPower = noPower;
            Overload = overload;
            EarlySwap = earlySwap;
            MeltdownSeconds = meltdownSeconds;
            Headroom = headroom;
        }
    }

    /// <summary>The owner's current mode and since when (game seconds), and the time now: the dwell's inputs (Hysteresis.OwnerHold).</summary>
    internal readonly struct OwnerState
    {
        /// <summary>The mode the owner is in.</summary>
        public readonly ReactorMode Mode;
        /// <summary>Game seconds it entered that mode.</summary>
        public readonly double Since;
        /// <summary>Game seconds now.</summary>
        public readonly double Now;

        /// <summary>Builds a state.</summary>
        public OwnerState(ReactorMode mode, double since, double now)
        {
            Mode = mode;
            Since = since;
            Now = now;
        }
    }

    /// <summary>The reactor owner's rules (2.22.8 §3.7): which mode the one owner is in, from a reading and its current state.</summary>
    internal static class ReactorRules
    {
        /// <summary>
        /// The mode for <paramref name="r"/> given the owner's state <paramref name="s"/> (Leave, Cool, PowerUp, Swap, Auto, else
        /// Ward; a change waits Hysteresis.OwnerHold unless the new mode is more urgent). C0 stub: Ward (K3 fills it).
        /// </summary>
        public static ReactorMode Mode(in ReactorReading r, in OwnerState s) => ReactorMode.Ward;
    }
}
