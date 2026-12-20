// contract 2.22.10 C0 (SPEC-2.22.10 §3.3, §4.1, D-10.4; design B7, D-7.18). Owner after fan-out: K3 (the driver in
// Logistics/Departure/Departure.Machine.cs; a refinement of the table is reported in NOTES-K3). The enums are frozen (append
// only). Pure: BCL and this mod's Domain types only; the times are Hysteresis' (CWP101). One Ground state (Idle) and two Held
// states (Ready and Missing, both held by a player at the helm; review G25): D10 holds, the machine checker (MACHINES) verifies it.
// C0 deviation from the spec's table (recorded in decisionLog): Recalling is a Timed state (recallwait → Missing) rather than
// Watched, because the spec moves it to Missing at its horizon and a Watched state never moves by itself; Checking's result
// is two events (Checked: everyone aboard → Ready; Stepped: someone outside → Recalling), since one (state, event) pair has
// one target.
// 2.22.10 review (departure-1, invariants-2, decisionLog G25): Missing is Held by the player at the helm, not Timed 30 s → Idle.
// A Timed Missing ended the recall (its jobs and the station gate) while the pilot still waited docked, and it entered Ready on
// AllAboard without a player at the helm. Now Missing leaves by AllAboard (→ Ready), HelmLeft or Undocked (→ Idle), as 2.22.9's
// helm hold did; its line is still said once. Two Held states and one Ground: D10 holds (MACHINES).
// Ref R137 (spec R-10.2; idea only): FakeFishGames/Barotrauma v1.15.40.0, Items/Components/DockingPort.cs :988-1000: Undock acts at
// once (no "about to undock" event), so the recall starts from the helm dwell (HelmHeld), never from the undock.
namespace CrewWorkPriorities
{
    /// <summary>Where the departure is (2.22.10 §3.3). Start: Idle.</summary>
    internal enum DepartureState : byte
    {
        /// <summary>平時: nobody is leaving (the Ground state).</summary>
        Idle,
        /// <summary>出港檢查: a player held the helm long enough; the safety check runs (Timed Hysteresis.DepartureChecking → Ready).</summary>
        Checking,
        /// <summary>待命出港: everyone is aboard and a player holds the helm (Held by 「玩家在駕駛台」).</summary>
        Ready,
        /// <summary>召回中: recall jobs are on the board (Timed &lt;Departure recallwait&gt; → Missing).</summary>
        Recalling,
        /// <summary>有人沒回: who is not back is said once, with a reason; the recall goes on while a player holds the helm (Held by 「玩家在駕駛台」).</summary>
        Missing,
    }

    /// <summary>What moves the departure.</summary>
    internal enum DepartureEvent : byte
    {
        /// <summary>A player of our crew held a crew sub's helm for &lt;Home recalldwell&gt; s, docked, past the start window and the cooldown.</summary>
        HelmHeld,
        /// <summary>Nobody holds the helm any more (for the release time).</summary>
        HelmLeft,
        /// <summary>The safety check ended with everyone of the crew aboard.</summary>
        Checked,
        /// <summary>A crew member is outside the sub (the check found one, or one stepped off while Ready).</summary>
        Stepped,
        /// <summary>Every recalled crew member is aboard.</summary>
        AllAboard,
        /// <summary>The sub undocked.</summary>
        Undocked,
        /// <summary>The sub docked (to our station or any outpost).</summary>
        DockedIn,
    }

    /// <summary>出港 (2.22.10 §3.3, B7): the departure machine; the recall becomes pinned board jobs while it is Recalling.</summary>
    internal static class DepartureMachine
    {
        /// <summary>The machine's name in the journal.</summary>
        public const string Name = "出港";
        /// <summary>The holder of Ready.</summary>
        public const string Holder = "玩家在駕駛台";
        /// <summary>The reason docking is ignored everywhere (a recall starts at the helm, not at the dock).</summary>
        private const string DockNoStart = "靠港本身不開始：要玩家在駕駛台";

        /// <summary>The §3.3 table; <paramref name="recallWait"/> is &lt;Departure recallwait&gt; (Recalling's timeout, seconds).</summary>
        public static MachineSpec<DepartureState, DepartureEvent> Spec(float recallWait) =>
            MachineSpec<DepartureState, DepartureEvent>.Define(Name, DepartureState.Idle)
                .Ground(DepartureState.Idle, "平時")
                .State(DepartureState.Checking, "出港檢查", Hysteresis.DepartureChecking, DepartureState.Ready)
                .Held(DepartureState.Ready, "待命出港", Holder)
                .State(DepartureState.Recalling, "召回中", recallWait, DepartureState.Missing)
                .Held(DepartureState.Missing, "有人沒回", Holder)
                .On(DepartureState.Idle, DepartureEvent.HelmHeld, DepartureState.Checking)
                .On(DepartureState.Checking, DepartureEvent.Checked, DepartureState.Ready)
                .On(DepartureState.Checking, DepartureEvent.Stepped, DepartureState.Recalling)
                .On(DepartureState.Checking, DepartureEvent.HelmLeft, DepartureState.Idle)
                .On(DepartureState.Checking, DepartureEvent.Undocked, DepartureState.Idle)
                .On(DepartureState.Ready, DepartureEvent.Stepped, DepartureState.Recalling)
                .On(DepartureState.Ready, DepartureEvent.HelmLeft, DepartureState.Idle)
                .On(DepartureState.Ready, DepartureEvent.Undocked, DepartureState.Idle)
                .On(DepartureState.Recalling, DepartureEvent.AllAboard, DepartureState.Ready)
                .On(DepartureState.Recalling, DepartureEvent.Undocked, DepartureState.Missing)
                .On(DepartureState.Recalling, DepartureEvent.HelmLeft, DepartureState.Idle)
                .On(DepartureState.Missing, DepartureEvent.AllAboard, DepartureState.Ready)
                .On(DepartureState.Missing, DepartureEvent.Undocked, DepartureState.Idle)
                .On(DepartureState.Missing, DepartureEvent.HelmLeft, DepartureState.Idle)
                // Rule 6: the pairs that change nothing, on purpose.
                .Ignore(DepartureEvent.DockedIn, DockNoStart)
                .Ignore(DepartureState.Idle, DepartureEvent.HelmLeft, "沒人要出港")
                .Ignore(DepartureState.Idle, DepartureEvent.Checked, "沒在檢查")
                .Ignore(DepartureState.Idle, DepartureEvent.Stepped, "沒人要出港：下船不召回")
                .Ignore(DepartureState.Idle, DepartureEvent.AllAboard, "沒在召回")
                .Ignore(DepartureState.Idle, DepartureEvent.Undocked, "沒人要出港")
                .Ignore(DepartureState.Checking, DepartureEvent.HelmHeld, "已在檢查")
                .Ignore(DepartureState.Checking, DepartureEvent.AllAboard, "檢查中：等檢查結果")
                .Ignore(DepartureState.Ready, DepartureEvent.HelmHeld, "已待命")
                .Ignore(DepartureState.Ready, DepartureEvent.Checked, "已檢查過")
                .Ignore(DepartureState.Ready, DepartureEvent.AllAboard, "大家已在船上")
                .Ignore(DepartureState.Recalling, DepartureEvent.HelmHeld, "已在召回")
                .Ignore(DepartureState.Recalling, DepartureEvent.Checked, "已在召回")
                .Ignore(DepartureState.Recalling, DepartureEvent.Stepped, "已在召回：新下船的人一起叫回")
                .Ignore(DepartureState.Missing, DepartureEvent.HelmHeld, "已點名：召回照樣進行")
                .Ignore(DepartureState.Missing, DepartureEvent.Checked, "已點名")
                .Ignore(DepartureState.Missing, DepartureEvent.Stepped, "已點名")
                .Build();
    }
}
