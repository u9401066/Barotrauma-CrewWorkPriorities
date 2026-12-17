// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.1, §19.3; SPEC-2.22.2.md §2.4 with the addendum's names). Owner after
// fan-out: K3 (the EnemyVessel kind's sources and any refinement of its table; a table change is reported in NOTES-K3).
// The enums' existing values are frozen (append only). Pure: BCL and this mod's Domain types only, no game type, no clock.
namespace CrewWorkPriorities
{
    /// <summary>What an incident is about (2.22.2: decisive for the enemy vessel only; Breach and Fire come in 2.22.4).</summary>
    internal enum IncidentKind
    {
        /// <summary>An enemy submarine within range (key: its Submarine.ID).</summary>
        EnemyVessel = 0,
    }

    /// <summary>Where an incident is (ADDENDUM §19.1, the names used for the enemy vessel).</summary>
    internal enum IncidentState
    {
        /// <summary>察覺: seen, nobody assigned yet.</summary>
        Detected = 0,
        /// <summary>沒人扛: detected and nobody assigned past its timeout.</summary>
        Unstaffed,
        /// <summary>已派: someone is assigned (a Gun lease aims at it, a Boarding or Extract lease exists).</summary>
        Assigned,
        /// <summary>交戰中: it fires, or we fire at it, or someone fights aboard it.</summary>
        Working,
        /// <summary>壓制、未肅清: no turret on it able to fire, but able hostiles aboard or within range.</summary>
        Contained,
        /// <summary>我方穩住: contained, and none of ours down on it and no Life/Ship dead letter aboard our sub for a while.</summary>
        Recovered,
        /// <summary>已肅清: no able hostile and no turret able to fire for a while; the post-battle phase runs inside it.</summary>
        Closed,
        /// <summary>結束: the owner said it is done, it vanished after it was cleared, or the cleared phase ran out (terminal: the run is removed).</summary>
        Retired,
    }

    /// <summary>What happens to an incident, as <see cref="IncidentRules.Next"/> derives it from the signals every second.</summary>
    internal enum IncidentEvent
    {
        /// <summary>Someone was assigned.</summary>
        Assign = 0,
        /// <summary>The fight is on (a launch from it, our turret at it, a fight aboard).</summary>
        Engage,
        /// <summary>No turret on it is able to fire.</summary>
        Silence,
        /// <summary>Ours held steady for the steady time (nobody of ours down on it, no Life/Ship dead letter).</summary>
        Steady,
        /// <summary>No able hostile and no able turret for the clear time.</summary>
        Clear,
        /// <summary>It fires again or an able hostile is seen (preempts from every state but Retired).</summary>
        Relapse,
        /// <summary>One of ours went down on it while recovered.</summary>
        Hurt,
        /// <summary>Its owner says the post-battle phase is done.</summary>
        Done,
        /// <summary>It is gone (out of range, destroyed, the level changed).</summary>
        Vanished,
        /// <summary>2.22.2 review (combat-10): nobody of ours has been assigned to it for the assigned timeout.</summary>
        Lapse,
        /// <summary>2.22.2 review (combat-3): an able hostile is seen again on a cleared vessel whose turrets are not firing.</summary>
        Reappear,
    }

    /// <summary>
    /// 事故狀態機 (ADDENDUM §19.1): the incident's states with their timeouts and transitions, as data
    /// (<see cref="MachineSpec{S, E}"/>). Detected 20 s → Unstaffed, Unstaffed 300 s → Detected; Assigned, Working, Contained
    /// and Recovered are resting (their exits are signals: Assigned goes back to Detected on Lapse, nobody assigned for
    /// <see cref="AssignedTimeout"/>); Closed lasts the salvage time and then retires.
    /// 2.22.2 review fix: Detected and Unstaffed also go to Contained on Silence (no turret able to fire for SilentFor);
    /// Closed goes to Contained on Reappear (an able hostile again, no turret of it firing).
    /// </summary>
    internal static class IncidentMachine
    {
        /// <summary>The enemy vessel's machine name in the journal ("[CWP 事故] 敵船 Dugong_NPC：…").</summary>
        public const string EnemyVesselName = "敵船";
        /// <summary>Seconds detected before nobody is assigned counts as unstaffed.</summary>
        public const float DetectedTimeout = 20f;
        /// <summary>Seconds unstaffed before it is looked at again as detected.</summary>
        public const float UnstaffedTimeout = 300f;
        /// <summary>Seconds assigned with nobody of ours assigned any more before it goes back to detected (IncidentEvent.Lapse).</summary>
        public const float AssignedTimeout = 60f;

        /// <summary>
        /// The enemy vessel's spec; <paramref name="closedFor"/> is the cleared phase's length (&lt;IncidentFixes salvagetime&gt;,
        /// fixed when the book is built). Relapse goes to Working from every state but Retired.
        /// </summary>
        public static MachineSpec<IncidentState, IncidentEvent> EnemyVessel(float closedFor) =>
            MachineSpec<IncidentState, IncidentEvent>.Define(EnemyVesselName, IncidentState.Detected)
                .State(IncidentState.Detected, "察覺", DetectedTimeout, IncidentState.Unstaffed)
                .State(IncidentState.Unstaffed, "沒人扛", UnstaffedTimeout, IncidentState.Detected)
                .Resting(IncidentState.Assigned, "已派")
                .Resting(IncidentState.Working, "交戰中")
                .Resting(IncidentState.Contained, "壓制、未肅清")
                .Resting(IncidentState.Recovered, "我方穩住")
                .State(IncidentState.Closed, "已肅清", closedFor, IncidentState.Retired)
                .Terminal(IncidentState.Retired, "結束")
                .On(IncidentState.Detected, IncidentEvent.Assign, IncidentState.Assigned)
                .On(IncidentState.Detected, IncidentEvent.Silence, IncidentState.Contained)
                .On(IncidentState.Detected, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Detected, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Unstaffed, IncidentEvent.Assign, IncidentState.Assigned)
                .On(IncidentState.Unstaffed, IncidentEvent.Silence, IncidentState.Contained)
                .On(IncidentState.Unstaffed, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Unstaffed, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Assigned, IncidentEvent.Engage, IncidentState.Working)
                .On(IncidentState.Assigned, IncidentEvent.Silence, IncidentState.Contained)
                .On(IncidentState.Assigned, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Assigned, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Assigned, IncidentEvent.Lapse, IncidentState.Detected)
                .On(IncidentState.Working, IncidentEvent.Silence, IncidentState.Contained)
                .On(IncidentState.Working, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Contained, IncidentEvent.Steady, IncidentState.Recovered)
                .On(IncidentState.Contained, IncidentEvent.Clear, IncidentState.Closed)
                .On(IncidentState.Contained, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Contained, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Recovered, IncidentEvent.Clear, IncidentState.Closed)
                .On(IncidentState.Recovered, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Recovered, IncidentEvent.Hurt, IncidentState.Contained)
                .On(IncidentState.Recovered, IncidentEvent.Vanished, IncidentState.Closed)
                .On(IncidentState.Closed, IncidentEvent.Relapse, IncidentState.Working)
                .On(IncidentState.Closed, IncidentEvent.Reappear, IncidentState.Contained)
                .On(IncidentState.Closed, IncidentEvent.Done, IncidentState.Retired)
                .On(IncidentState.Closed, IncidentEvent.Vanished, IncidentState.Retired)
                .Build();
    }
}
