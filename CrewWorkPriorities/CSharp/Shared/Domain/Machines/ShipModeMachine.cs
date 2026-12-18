// contract 2.22.4 C0 (SPEC-2.22.4 §3.3, §4.2; the spec's Domain/Machines/ShipMode.cs is named after its class here, since
// the structure check wants a file's first name to be a type in it and ShipMode is the Board facade). Owner after fan-out:
// K2 (the explicit ignores for rule 6, review of the table). Pure: BCL and this mod's Domain types only. 2.22.4 K2: the
// ignores; the table reviewed against ShipModeRules.Next (every event Next raises has its edge from the state it is raised in).
namespace CrewWorkPriorities
{
    /// <summary>The whole ship's mode (L0, 2.22.4 §3.3). Start: Cruising.</summary>
    internal enum ShipModeState : byte
    {
        /// <summary>靠港: docked to an outpost (Held by the dock).</summary>
        Docked,
        /// <summary>航行: nothing going on (the Ground state).</summary>
        Cruising,
        /// <summary>警戒: a threat seen (an enemy vessel detected, a monster in sonar range, a known fire or breach).</summary>
        Alert,
        /// <summary>戰鬥: in combat or boarded, or an enemy vessel assigned or fighting.</summary>
        Combat,
        /// <summary>進水: damage control at crisis level, or the sub sinking.</summary>
        Flooding,
        /// <summary>棄船: the whole ship is being abandoned (2.22.3 has no whole-ship call: fed false, the edge stays).</summary>
        Abandon,
    }

    /// <summary>What moves the ship's mode (derived by ShipModeRules.Next from ShipSignals, one per tick).</summary>
    internal enum ShipModeEvent : byte
    {
        /// <summary>Docked to an outpost.</summary>
        DockedIn,
        /// <summary>Undocked.</summary>
        Undocked,
        /// <summary>A threat is seen.</summary>
        ThreatSeen,
        /// <summary>In combat, boarded, or an enemy vessel engaged.</summary>
        Engaged,
        /// <summary>Damage control in crisis, or sinking.</summary>
        FloodCrisis,
        /// <summary>The whole ship is abandoned.</summary>
        AbandonCall,
        /// <summary>Everything above the Ground state has been false for the settle time (Hysteresis.ShipSettle).</summary>
        Settled,
    }

    /// <summary>
    /// 船況狀態機 (L0, §3.3) as data. Priority Abandon &gt; Flooding &gt; Combat &gt; Alert: a higher mode's event moves a lower
    /// mode at once (and is preempting); a higher mode steps down only by a lower event or Settled, which the rules raise once
    /// its own signal has been false for the settle time (no double hold: the sources already hold). The timeouts are I2
    /// ceilings for a stuck signal (APPROX A20). C0 deviation, recorded in the C0 note: Docked also leaves on Engaged and
    /// AbandonCall (a boarding at the dock must not stay calm).
    /// </summary>
    internal static class ShipModeMachine
    {
        /// <summary>The machine's name in the journal ("[CWP 船況] 船況：航行 → 戰鬥").</summary>
        public const string Name = "船況";

        /// <summary>The spec (built per call; the facade keeps one).</summary>
        public static MachineSpec<ShipModeState, ShipModeEvent> Spec() =>
            MachineSpec<ShipModeState, ShipModeEvent>.Define(Name, ShipModeState.Cruising)
                .Held(ShipModeState.Docked, "靠港", "靠港")
                .Ground(ShipModeState.Cruising, "航行")
                .State(ShipModeState.Alert, "警戒", Hysteresis.AlertCeiling, ShipModeState.Cruising)
                .State(ShipModeState.Combat, "戰鬥", Hysteresis.CombatCeiling, ShipModeState.Alert)
                .State(ShipModeState.Flooding, "進水", Hysteresis.FloodingCeiling, ShipModeState.Alert)
                .State(ShipModeState.Abandon, "棄船", Hysteresis.AbandonCeiling, ShipModeState.Flooding)
                .Preempts(ShipModeEvent.AbandonCall)
                .Preempts(ShipModeEvent.FloodCrisis)
                .Preempts(ShipModeEvent.Engaged)
                .On(ShipModeState.Cruising, ShipModeEvent.DockedIn, ShipModeState.Docked)
                .On(ShipModeState.Cruising, ShipModeEvent.ThreatSeen, ShipModeState.Alert)
                .On(ShipModeState.Cruising, ShipModeEvent.Engaged, ShipModeState.Combat)
                .On(ShipModeState.Cruising, ShipModeEvent.FloodCrisis, ShipModeState.Flooding)
                .On(ShipModeState.Cruising, ShipModeEvent.AbandonCall, ShipModeState.Abandon)
                .On(ShipModeState.Docked, ShipModeEvent.Undocked, ShipModeState.Cruising)
                .On(ShipModeState.Docked, ShipModeEvent.ThreatSeen, ShipModeState.Alert)
                .On(ShipModeState.Docked, ShipModeEvent.Engaged, ShipModeState.Combat)
                .On(ShipModeState.Docked, ShipModeEvent.FloodCrisis, ShipModeState.Flooding)
                .On(ShipModeState.Docked, ShipModeEvent.AbandonCall, ShipModeState.Abandon)
                .On(ShipModeState.Alert, ShipModeEvent.DockedIn, ShipModeState.Docked)
                .On(ShipModeState.Alert, ShipModeEvent.Engaged, ShipModeState.Combat)
                .On(ShipModeState.Alert, ShipModeEvent.FloodCrisis, ShipModeState.Flooding)
                .On(ShipModeState.Alert, ShipModeEvent.AbandonCall, ShipModeState.Abandon)
                .On(ShipModeState.Alert, ShipModeEvent.Settled, ShipModeState.Cruising)
                .On(ShipModeState.Combat, ShipModeEvent.FloodCrisis, ShipModeState.Flooding)
                .On(ShipModeState.Combat, ShipModeEvent.AbandonCall, ShipModeState.Abandon)
                .On(ShipModeState.Combat, ShipModeEvent.ThreatSeen, ShipModeState.Alert)
                .On(ShipModeState.Combat, ShipModeEvent.Settled, ShipModeState.Cruising)
                .On(ShipModeState.Flooding, ShipModeEvent.AbandonCall, ShipModeState.Abandon)
                .On(ShipModeState.Flooding, ShipModeEvent.Engaged, ShipModeState.Combat)
                .On(ShipModeState.Flooding, ShipModeEvent.ThreatSeen, ShipModeState.Alert)
                .On(ShipModeState.Flooding, ShipModeEvent.Settled, ShipModeState.Cruising)
                .On(ShipModeState.Abandon, ShipModeEvent.FloodCrisis, ShipModeState.Flooding)
                .On(ShipModeState.Abandon, ShipModeEvent.Engaged, ShipModeState.Combat)
                .On(ShipModeState.Abandon, ShipModeEvent.ThreatSeen, ShipModeState.Alert)
                .On(ShipModeState.Abandon, ShipModeEvent.Settled, ShipModeState.Cruising)
                // 2.22.4 K2 (rule 6): the pairs that change nothing, on purpose.
                .Ignore(ShipModeEvent.Undocked, "只有靠港時離港才有意義")
                .Ignore(ShipModeEvent.DockedIn, "戰鬥、進水或棄船中靠港仍照危機算：安靜下來回到航行後才進靠港")
                .Ignore(ShipModeState.Cruising, ShipModeEvent.Settled, "已經在航行")
                .Ignore(ShipModeState.Docked, ShipModeEvent.Settled, "靠港由碼頭撐著，安靜不會讓它離開")
                .Ignore(ShipModeState.Alert, ShipModeEvent.ThreatSeen, "已經在警戒")
                .Ignore(ShipModeState.Combat, ShipModeEvent.Engaged, "已經在戰鬥")
                .Ignore(ShipModeState.Flooding, ShipModeEvent.FloodCrisis, "已經在進水")
                .Ignore(ShipModeState.Abandon, ShipModeEvent.AbandonCall, "已經在棄船")
                .Build();
    }
}
