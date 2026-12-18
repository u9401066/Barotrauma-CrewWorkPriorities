// contract 2.22.8 C0 (SPEC-2.22.8 §3.7, §4.1, D-8.27); K3 filled Mode (with Wanted and Urgency). The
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
        /// <summary>The reactor is switched on (vanilla's PowerOn; 2.22.8 review reactor-power-3: an off spare is not ours to switch on).</summary>
        public readonly bool PowerOn;
        /// <summary>A circuit drives it through set_fissionrate / set_turbineoutput (vanilla's CurrentlyControlledBySignals, Reactor.cs :115 @ v1.15.40.0, Ref R126; review reactor-power-4).</summary>
        public readonly bool BySignals;

        /// <summary>Builds a reading.</summary>
        public ReactorReading(float temperature, float fission, float target, bool autoTemp, bool lastUserWasPlayer, float fuelLeft,
            int rodsSpent, bool overheat, bool noPower, bool overload, bool earlySwap, float meltdownSeconds, float headroom,
            bool powerOn = true, bool bySignals = false)
        {
            PowerOn = powerOn;
            BySignals = bySignals;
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
        /// The mode for <paramref name="r"/> given the owner's state <paramref name="s"/>: the wanted mode (<see cref="Wanted"/>)
        /// at once when it is the same or more urgent (<see cref="Urgency"/>); a less urgent one only after the current mode has
        /// gone <see cref="Hysteresis.OwnerHold"/> seconds unwanted. <see cref="OwnerState.Since"/> is the last second the
        /// current mode was still wanted (the caller refreshes it while it is), so the dwell is counted from when its need
        /// went, not from when it began (D-8.27: a rule with a dwell, not a tracked machine).
        /// </summary>
        public static ReactorMode Mode(in ReactorReading r, in OwnerState s)
        {
            var wanted = Wanted(r);
            if (wanted == s.Mode || Urgency(wanted) > Urgency(s.Mode)) { return wanted; }
            return s.Now - s.Since >= Hysteresis.OwnerHold ? wanted : s.Mode;
        }

        /// <summary>
        /// The mode the reading asks for now, the most urgent first: Leave (the meltdown blast is coming: a finite
        /// <see cref="ReactorReading.MeltdownSeconds"/>), Cool (overheating), Swap ahead of PowerUp when the reactor has no fuel
        /// left and a swap is asked (the swap is what restores power; review reactor-power-2), PowerUp (no power, or the source is
        /// down), Swap (a spent rod, or the early swap in danger), Auto (on manual, no player its last user, switched on and not
        /// driven by a circuit: reviews reactor-power-3/4), else Ward (watch the fuel; the caller offers it only while the
        /// warden's own rule wants one).
        /// </summary>
        public static ReactorMode Wanted(in ReactorReading r)
        {
            if (!float.IsInfinity(r.MeltdownSeconds) && !float.IsNaN(r.MeltdownSeconds)) { return ReactorMode.Leave; }
            if (r.Overheat) { return ReactorMode.Cool; }
            bool swap = r.RodsSpent > 0 || r.EarlySwap;
            if (r.NoPower && swap && r.FuelLeft <= 0f) { return ReactorMode.Swap; }
            if (r.NoPower) { return ReactorMode.PowerUp; }
            if (swap) { return ReactorMode.Swap; }
            if (!r.AutoTemp && !r.LastUserWasPlayer && r.PowerOn && !r.BySignals) { return ReactorMode.Auto; }
            return ReactorMode.Ward;
        }

        /// <summary>How urgent a mode is (higher first): Leave 5, Cool 4, PowerUp 3, Swap 2, Auto 1, Ward 0.</summary>
        public static int Urgency(ReactorMode mode) => mode switch
        {
            ReactorMode.Leave => 5,
            ReactorMode.Cool => 4,
            ReactorMode.PowerUp => 3,
            ReactorMode.Swap => 2,
            ReactorMode.Auto => 1,
            _ => 0,
        };
    }
}
