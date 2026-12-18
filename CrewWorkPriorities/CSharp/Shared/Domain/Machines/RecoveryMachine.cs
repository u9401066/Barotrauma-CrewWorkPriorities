// contract 2.22.5 C0 (SPEC-2.22.5 §3.2, §4.1). Owner after fan-out: K2 (refinement of the table and of Next, reported in
// NOTES-K2). The enums are frozen (append only). Pure: BCL and this mod's Domain types only, no game type, no clock.
// C0 wrote the §3.2 table in full (so MachineCatalog is final at C0 and the checker passes): Armed is Watched, not Held
// (D-5.7: D10's Held is for holders outside CWP; here the holder is CWP's own incident). Idea only: fire-service
// "overhaul" and "return to service" after "under control" (Ref R58), damage-control boundaries removed only after the
// casualty is controlled (Ref R59).
namespace CrewWorkPriorities
{
    /// <summary>Where one recovery checklist is (2.22.5 §3.2, 回到備戰). Start: Armed.</summary>
    internal enum RecoveryState : byte
    {
        /// <summary>等事故穩定: the incident reached Contained; the list waits for it to settle and the ship to be quiet (Watched).</summary>
        Armed,
        /// <summary>收尾中: the gate items are being worked (Timed by &lt;IncidentFixes recoverydeadline&gt;, then Overdue).</summary>
        Running,
        /// <summary>逾時: past the deadline, still working; gives up after the grace (Timed, then Retired with one line).</summary>
        Overdue,
        /// <summary>完成: every gate item Done or Waived; lingers a moment for the line (Timed, then Retired).</summary>
        Complete,
        /// <summary>結束: the run is removed (terminal).</summary>
        Retired,
    }

    /// <summary>What moves a checklist (derived by <see cref="RecoveryMachine.Next"/> from <see cref="RecoverySignals"/> once a second).</summary>
    internal enum RecoveryEvent : byte
    {
        /// <summary>The incident settled and the ship is quiet: start working the list.</summary>
        Ready,
        /// <summary>Every gate item is Done or Waived.</summary>
        AllDone,
        /// <summary>The incident relapsed, or the ship is no longer quiet: back to waiting (preempting: no dwell delays it).</summary>
        Hold,
        /// <summary>The incident vanished before it was contained, or the round ended.</summary>
        Cancel,
    }

    /// <summary>One checklist's signals this second (built by RecoveryBook from the incident book, the ship mode and the items).</summary>
    internal readonly struct RecoverySignals
    {
        /// <summary>The incident is Recovered, Closed or retired after Recovered (EnemyVessel: PostBattle.After).</summary>
        public readonly bool Settled;
        /// <summary>The incident went back to Detected..Working, or a new incident of the same kind opened on a hull of this list.</summary>
        public readonly bool Relapsed;
        /// <summary>The ship is quiet (RecoveryBook.Quiet: ShipMode Cruising, Alert or Docked; the old flags with shipmode off).</summary>
        public readonly bool Quiet;
        /// <summary>The incident retired without ever reaching Contained, or the round ends.</summary>
        public readonly bool Gone;
        /// <summary>Every Gate item is Done or Waived.</summary>
        public readonly bool AllGates;

        /// <summary>Builds the signals.</summary>
        public RecoverySignals(bool settled, bool relapsed, bool quiet, bool gone, bool allGates)
        {
            Settled = settled;
            Relapsed = relapsed;
            Quiet = quiet;
            Gone = gone;
            AllGates = allGates;
        }
    }

    /// <summary>
    /// 收尾 (2.22.5 §3.2): one small machine per checklist, keyed (incident kind, incident key) by RecoveryBook. The
    /// incident's own states are its gate (it arms at Contained, runs from Recovered on), because a breach or fire incident
    /// retires about 10 s after Closed and one round of work may follow several incidents (D-5.6).
    /// </summary>
    internal static class RecoveryMachine
    {
        /// <summary>The machine's name in the journal ("[CWP 狀態] 收尾 …").</summary>
        public const string Name = "收尾";

        /// <summary>The spec; <paramref name="deadline"/> is &lt;IncidentFixes recoverydeadline&gt; (seconds Running may last before Overdue).</summary>
        public static MachineSpec<RecoveryState, RecoveryEvent> Spec(float deadline) =>
            MachineSpec<RecoveryState, RecoveryEvent>.Define(Name, RecoveryState.Armed)
                .Watched(RecoveryState.Armed, "等事故穩定", Hysteresis.RecoveryArmHorizon)
                .State(RecoveryState.Running, "收尾中", deadline, RecoveryState.Overdue)
                .Dwell(RecoveryState.Running, Hysteresis.RecoveryRunDwell)
                .State(RecoveryState.Overdue, "逾時", Hysteresis.RecoveryOverdueGrace, RecoveryState.Retired)
                .State(RecoveryState.Complete, "完成", Hysteresis.RecoveryLinger, RecoveryState.Retired)
                .Terminal(RecoveryState.Retired, "結束")
                .Preempts(RecoveryEvent.Hold)
                .On(RecoveryState.Armed, RecoveryEvent.Ready, RecoveryState.Running)
                .On(RecoveryState.Armed, RecoveryEvent.Cancel, RecoveryState.Retired)
                .On(RecoveryState.Running, RecoveryEvent.AllDone, RecoveryState.Complete)
                .On(RecoveryState.Running, RecoveryEvent.Hold, RecoveryState.Armed)
                .On(RecoveryState.Running, RecoveryEvent.Cancel, RecoveryState.Retired)
                .On(RecoveryState.Overdue, RecoveryEvent.AllDone, RecoveryState.Complete)
                .On(RecoveryState.Overdue, RecoveryEvent.Hold, RecoveryState.Armed)
                .On(RecoveryState.Overdue, RecoveryEvent.Cancel, RecoveryState.Retired)
                .On(RecoveryState.Complete, RecoveryEvent.Cancel, RecoveryState.Retired)
                // Rule 6: the pairs that change nothing, on purpose (§3.2).
                .Ignore(RecoveryState.Running, RecoveryEvent.Ready, "已在收尾")
                .Ignore(RecoveryState.Overdue, RecoveryEvent.Ready, "已在收尾")
                .Ignore(RecoveryState.Complete, RecoveryEvent.Ready, "已完成")
                .Ignore(RecoveryState.Armed, RecoveryEvent.AllDone, "還沒開始")
                .Ignore(RecoveryState.Complete, RecoveryEvent.AllDone, "已完成")
                .Ignore(RecoveryState.Armed, RecoveryEvent.Hold, "已在等")
                .Ignore(RecoveryState.Complete, RecoveryEvent.Hold, "已完成")
                .Build();

        /// <summary>
        /// The event of this second (§3.2 RecoveryRules.Next): Gone cancels; a relapse, or a ship no longer quiet while
        /// Running or Overdue, holds; Armed with the incident settled and the ship quiet is Ready; Running or Overdue with
        /// every gate item done is AllDone; otherwise none (the timeouts move the run).
        /// </summary>
        public static RecoveryEvent? Next(in RecoverySignals s, RecoveryState now)
        {
            if (now == RecoveryState.Retired) { return null; }
            if (s.Gone) { return RecoveryEvent.Cancel; }
            bool working = now == RecoveryState.Running || now == RecoveryState.Overdue;
            if (s.Relapsed && now != RecoveryState.Armed && now != RecoveryState.Complete) { return RecoveryEvent.Hold; }
            if (working && !s.Quiet) { return RecoveryEvent.Hold; }
            if (now == RecoveryState.Armed) { return s.Settled && s.Quiet && !s.Relapsed ? RecoveryEvent.Ready : (RecoveryEvent?)null; }
            if (working && s.AllGates) { return RecoveryEvent.AllDone; }
            return null;
        }
    }
}
