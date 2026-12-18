// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §19.1, §19.3; SPEC-2.22.2.md §2.4 with the addendum's names). Owner after
// fan-out: K3 (the EnemyVessel kind's sources and any refinement of its table; a table change is reported in NOTES-K3).
// The enums' existing values are frozen (append only). Pure: BCL and this mod's Domain types only, no game type, no clock.
// 2.22.4 C0 (SPEC-2.22.4 §3.4, §4.2): IncidentKind.Breach/Fire, the events Arrive/Contain/Drop/Recover and the Breach()/Fire()
// specs (the §3.4 table) are frozen surface. Owner after fan-out: K3 (the explicit ignores of the enemy-vessel events and
// rule 6, EnemyVessel's four Resting states to Watched 600/1800/900/900, any refinement reported in NOTES-K3).
// 2.22.4 K3: done. Every (state, event) pair is an edge or an explicit ignore with its reason (rule 6). The enemy vessel's
// Assigned/Working/Contained/Recovered are Watched 600/1800/900/900 s as the spec says (§4; the horizons in Hysteresis;
// 2.22.4 recheck r2a-6 undid the review's Held, which D10 does not cover: its holders are a player's order, downed and
// docked). The hazard states follow the fire-service incident phases (dispatched, on scene, under control, overhaul,
// cleared; idea only, Ref R46).
// 2.22.6 C0 (SPEC-2.22.6 §3.4, §4.1): IncidentKind.Casualty = 3, CasualtyName and Casualty() (the hazard table, Hysteresis.Casualty)
// are frozen surface. Owner after fan-out: K1 (its feed; a table change is reported in NOTES-K1).
namespace CrewWorkPriorities
{
    /// <summary>What an incident is about (2.22.2: the enemy vessel; 2.22.4: breaches and fires, keyed by hull).</summary>
    internal enum IncidentKind
    {
        /// <summary>An enemy submarine within range (key: its Submarine.ID).</summary>
        EnemyVessel = 0,
        /// <summary>2.22.4: a hull with a known open outer gap (key: the hull's ID).</summary>
        Breach = 1,
        /// <summary>2.22.4: a hull with a known fire (key: the hull's ID).</summary>
        Fire = 2,
        /// <summary>
        /// 2.22.6 (C0, SPEC-2.22.6 §3.4): a patient whose care is a life (key: the patient's ID), on the hazard table with its own
        /// times; fed by the care plan (K1, &lt;CareFixes careplan&gt;). Not an input of the ship mode and never a recovery list.
        /// </summary>
        Casualty = 3,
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
        /// <summary>2.22.4 (Breach, Fire): an assigned hand is on site.</summary>
        Arrive,
        /// <summary>2.22.4 (Breach, Fire): the hazard is contained (outer gaps closed, no fire source).</summary>
        Contain,
        /// <summary>2.22.4 (Breach, Fire): the assigned hand is gone (lease lost) before it was contained.</summary>
        Drop,
        /// <summary>2.22.4 (Breach, Fire): the room is back (water low; air and heat back).</summary>
        Recover,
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
                .Watched(IncidentState.Assigned, "已派", Hysteresis.EnemyAssignedHorizon)
                .Watched(IncidentState.Working, "交戰中", Hysteresis.EnemyWorkingHorizon)
                .Watched(IncidentState.Contained, "壓制、未肅清", Hysteresis.EnemyContainedHorizon)
                .Watched(IncidentState.Recovered, "我方穩住", Hysteresis.EnemyRecoveredHorizon)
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
                // 2.22.4 (rule 6): each event is ignored where the table has no edge for it, with the reason.
                .Ignore(IncidentEvent.Arrive, HazardOnly)
                .Ignore(IncidentEvent.Contain, HazardOnly)
                .Ignore(IncidentEvent.Drop, HazardOnly)
                .Ignore(IncidentEvent.Recover, HazardOnly)
                .Ignore(IncidentEvent.Assign, "已有人派，或已在交戰／壓制之後")
                .Ignore(IncidentEvent.Engage, "只在已派時轉交戰；其他狀態的開火是 Relapse")
                .Ignore(IncidentEvent.Silence, "已壓制或已肅清")
                .Ignore(IncidentEvent.Steady, "只在壓制時看我方穩不穩")
                .Ignore(IncidentEvent.Clear, "只在壓制或穩住時肅清")
                .Ignore(IncidentEvent.Relapse, "已在交戰")
                .Ignore(IncidentEvent.Hurt, "只在我方穩住時退回壓制")
                .Ignore(IncidentEvent.Done, "只有已肅清的戰後階段會做完")
                .Ignore(IncidentEvent.Lapse, "只在已派時看有沒有人")
                .Ignore(IncidentEvent.Reappear, "只在已肅清時看敵人又出現")
                .Ignore(IncidentState.Retired, IncidentEvent.Vanished, Ended)
                .Build();

        /// <summary>2.22.4: the breach incident's machine name in the journal ("[CWP 事故] 破洞 機艙：…").</summary>
        public const string BreachName = "破洞";
        /// <summary>2.22.4: the fire incident's machine name in the journal ("[CWP 事故] 火災 廚房：…").</summary>
        public const string FireName = "火災";
        /// <summary>2.22.6 (C0, §3.4): the casualty incident's machine name in the journal ("[CWP 事故] 傷患 Lindy：…").</summary>
        public const string CasualtyName = "傷患";
        /// <summary>2.22.4: the reason the hazard events are ignored by the enemy vessel.</summary>
        private const string HazardOnly = "破洞與火災專用";
        /// <summary>2.22.4: the reason the enemy-vessel events are ignored by the hazards (§3.4).</summary>
        private const string VesselOnly = "敵船專用";
        /// <summary>2.22.4: the reason a retired run ignores Vanished.</summary>
        private const string Ended = "已結束";

        /// <summary>2.22.4 (§3.4): the breach incident's spec, its times from <see cref="Hysteresis.Breach"/> (APPROX A22).</summary>
        public static MachineSpec<IncidentState, IncidentEvent> Breach() => Hazard(BreachName, Hysteresis.Breach);

        /// <summary>2.22.4 (§3.4): the fire incident's spec, its times from <see cref="Hysteresis.Fire"/> (APPROX A22).</summary>
        public static MachineSpec<IncidentState, IncidentEvent> Fire() => Hazard(FireName, Hysteresis.Fire);

        /// <summary>
        /// 2.22.6 (C0, SPEC-2.22.6 §3.4, D-6.6): the casualty incident's spec: the hazard table with
        /// <see cref="Hysteresis.Casualty"/>'s times (APPROX A46); its Deferred is the care plan's one reason.
        /// </summary>
        public static MachineSpec<IncidentState, IncidentEvent> Casualty() => Hazard(CasualtyName, Hysteresis.Casualty);

        /// <summary>
        /// The §3.4 table, the same for both kinds: Detected (Timed) and Unstaffed (Watched) —Assign→ Assigned (Watched)
        /// —Arrive→ Working (Watched) —Contain→ Contained (Timed → Recovered) —Recover→ Recovered (Timed → Closed) —Done→
        /// Closed (Timed → Retired); Assigned/Working —Drop→ Unstaffed; Contained/Recovered —Relapse→ Detected; every
        /// non-terminal state —Vanished→ Retired. Every other pair is ignored with its reason (the enemy-vessel events:
        /// "敵船專用").
        /// </summary>
        private static MachineSpec<IncidentState, IncidentEvent> Hazard(string name, Hysteresis.HazardTimes t)
        {
            var b = MachineSpec<IncidentState, IncidentEvent>.Define(name, IncidentState.Detected)
                .State(IncidentState.Detected, "察覺", t.Detected, IncidentState.Unstaffed)
                .Watched(IncidentState.Unstaffed, "沒人管", t.Unstaffed)
                .Watched(IncidentState.Assigned, "已派", t.Assigned)
                .Watched(IncidentState.Working, "處理中", t.Working)
                .State(IncidentState.Contained, "已控制", t.Contained, IncidentState.Recovered)
                .State(IncidentState.Recovered, "恢復", t.Recovered, IncidentState.Closed)
                .State(IncidentState.Closed, "結案", t.Closed, IncidentState.Retired)
                .Terminal(IncidentState.Retired, "結束")
                .On(IncidentState.Detected, IncidentEvent.Assign, IncidentState.Assigned)
                .On(IncidentState.Unstaffed, IncidentEvent.Assign, IncidentState.Assigned)
                .On(IncidentState.Assigned, IncidentEvent.Arrive, IncidentState.Working)
                .On(IncidentState.Working, IncidentEvent.Contain, IncidentState.Contained)
                .On(IncidentState.Contained, IncidentEvent.Recover, IncidentState.Recovered)
                .On(IncidentState.Recovered, IncidentEvent.Done, IncidentState.Closed)
                .On(IncidentState.Assigned, IncidentEvent.Drop, IncidentState.Unstaffed)
                .On(IncidentState.Working, IncidentEvent.Drop, IncidentState.Unstaffed)
                .On(IncidentState.Contained, IncidentEvent.Relapse, IncidentState.Detected)
                .On(IncidentState.Recovered, IncidentEvent.Relapse, IncidentState.Detected);
            foreach (var s in new[] { IncidentState.Detected, IncidentState.Unstaffed, IncidentState.Assigned, IncidentState.Working,
                IncidentState.Contained, IncidentState.Recovered, IncidentState.Closed })
            {
                b.On(s, IncidentEvent.Vanished, IncidentState.Retired);
            }
            // 2.22.4 K3 (rule 6): the enemy vessel's own events, and each hazard event where the table has no edge for it.
            foreach (var e in new[] { IncidentEvent.Engage, IncidentEvent.Silence, IncidentEvent.Steady, IncidentEvent.Clear,
                IncidentEvent.Hurt, IncidentEvent.Lapse, IncidentEvent.Reappear })
            {
                b.Ignore(e, VesselOnly);
            }
            return b.Ignore(IncidentEvent.Assign, "已有人派，或已控制")
                .Ignore(IncidentEvent.Arrive, "只在已派時算到場")
                .Ignore(IncidentEvent.Contain, "只在處理中時算控制住")
                .Ignore(IncidentEvent.Drop, "只在已派或處理中時算沒人了")
                .Ignore(IncidentEvent.Recover, "只在已控制時算恢復")
                .Ignore(IncidentEvent.Done, "只在恢復時結案")
                .Ignore(IncidentEvent.Relapse, "還沒控制住：又出現不是復發")
                .Ignore(IncidentState.Retired, IncidentEvent.Vanished, Ended)
                .Build();
        }
    }
}
