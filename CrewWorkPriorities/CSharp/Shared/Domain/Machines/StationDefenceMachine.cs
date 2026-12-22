// 2.23.0 K2 (SPEC-2.23.0 §2, docs/design/2.23-STATION.md). Pure: BCL and this mod's Domain types only.
namespace CrewWorkPriorities
{
    /// <summary>Where the defence of our station stands (2.23.0). Start: Quiet.</summary>
    internal enum StationDefenceState : byte
    {
        /// <summary>平時: nothing threatens the station.</summary>
        Quiet,
        /// <summary>警戒: an enemy is outside, near the station or the docked sub; nobody hostile is known inside.</summary>
        Alert,
        /// <summary>守站: a known intruder is in the station.</summary>
        Defend,
        /// <summary>清理: the enemy is gone; the wounded, the fires and the leaks go before the chores.</summary>
        Clear,
    }

    /// <summary>What moves the station's defence (derived by <see cref="StationDefenceRules.Next"/>, one per step).</summary>
    internal enum StationDefenceEvent : byte
    {
        /// <summary>An enemy outside, near.</summary>
        ThreatSeen,
        /// <summary>The crew knows of an intruder in the station.</summary>
        IntruderKnown,
        /// <summary>No enemy for the settle time.</summary>
        Settled,
        /// <summary>Nothing urgent left from the attack.</summary>
        Done,
        /// <summary>The station is no longer ours to look after (undocked with nobody in it).</summary>
        Left,
    }

    /// <summary>
    /// 哨站防守 as data (2.23.0): Quiet → Alert → Defend → Clear → Quiet. An intruder moves every state at once
    /// (preempting); an enemy that is gone only counts after the settle time (the rules hold it), so someone stepping between
    /// two rooms never ends the alarm. The timeouts are I2 ceilings for a stuck signal; Clear's is the longest the chores
    /// wait for the wounded and the repairs (<see cref="Hysteresis.StationClearCeiling"/>).
    /// </summary>
    internal static class StationDefenceMachine
    {
        /// <summary>The machine's name in the journal ("[CWP 守站] 哨站防守 哨站：平時 → 守站").</summary>
        public const string Name = "哨站防守";

        /// <summary>The spec (built per call; the feature keeps one).</summary>
        public static MachineSpec<StationDefenceState, StationDefenceEvent> Spec() =>
            MachineSpec<StationDefenceState, StationDefenceEvent>.Define(Name, StationDefenceState.Quiet)
                .Ground(StationDefenceState.Quiet, "平時")
                .State(StationDefenceState.Alert, "警戒", Hysteresis.StationAlertCeiling, StationDefenceState.Clear)
                .State(StationDefenceState.Defend, "守站", Hysteresis.CombatCeiling, StationDefenceState.Clear)
                .State(StationDefenceState.Clear, "清理", Hysteresis.StationClearCeiling, StationDefenceState.Quiet)
                .Preempts(StationDefenceEvent.IntruderKnown)
                .On(StationDefenceState.Quiet, StationDefenceEvent.ThreatSeen, StationDefenceState.Alert)
                .On(StationDefenceState.Quiet, StationDefenceEvent.IntruderKnown, StationDefenceState.Defend)
                .On(StationDefenceState.Alert, StationDefenceEvent.IntruderKnown, StationDefenceState.Defend)
                .On(StationDefenceState.Alert, StationDefenceEvent.Settled, StationDefenceState.Clear)
                .On(StationDefenceState.Alert, StationDefenceEvent.Left, StationDefenceState.Quiet)
                .On(StationDefenceState.Defend, StationDefenceEvent.ThreatSeen, StationDefenceState.Alert)
                .On(StationDefenceState.Defend, StationDefenceEvent.Settled, StationDefenceState.Clear)
                .On(StationDefenceState.Defend, StationDefenceEvent.Left, StationDefenceState.Quiet)
                .On(StationDefenceState.Clear, StationDefenceEvent.ThreatSeen, StationDefenceState.Alert)
                .On(StationDefenceState.Clear, StationDefenceEvent.IntruderKnown, StationDefenceState.Defend)
                .On(StationDefenceState.Clear, StationDefenceEvent.Done, StationDefenceState.Quiet)
                .On(StationDefenceState.Clear, StationDefenceEvent.Left, StationDefenceState.Quiet)
                .Ignore(StationDefenceState.Quiet, StationDefenceEvent.Settled, "本來就平靜")
                .Ignore(StationDefenceState.Quiet, StationDefenceEvent.Done, "沒有要清理的")
                .Ignore(StationDefenceState.Quiet, StationDefenceEvent.Left, "離開平靜的哨站不用做什麼")
                .Ignore(StationDefenceState.Alert, StationDefenceEvent.ThreatSeen, "已經在警戒")
                .Ignore(StationDefenceState.Alert, StationDefenceEvent.Done, "警戒不看清理做完沒有")
                .Ignore(StationDefenceState.Defend, StationDefenceEvent.IntruderKnown, "已經在守站")
                .Ignore(StationDefenceState.Defend, StationDefenceEvent.Done, "守站不看清理做完沒有")
                .Ignore(StationDefenceState.Clear, StationDefenceEvent.Settled, "已經在清理")
                .Build();
    }
}
