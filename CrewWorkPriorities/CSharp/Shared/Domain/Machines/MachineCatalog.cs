// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (escort/warden mirrors if cut item 1 ships). Pure.
// The static machine checker's list: tools/replay's "machines" mode (inspect.ps1 machines, check-all) validates every spec
// here and prints "MACHINES specs=N states=S edges=E ignored=I problems=P"; cwp_board check's group 狀態機 asks it at runtime.
// 2.22.4 K2: Problem is the one validation every Tracked and the checker ask (rules 1-8, MachineSpec.Validate.cs). The §7 local
// stub list (incident specs checked without rule 6 until K3's ignore tables landed) was removed at the merge: every rule applies.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Every machine spec of the mod, built with the parameters the game uses by default (the casualty settle time, the
    /// salvage time), so no spec escapes the checker (inspect rule CWP103: every Tracked is built from a factory called here).
    /// </summary>
    internal static class MachineCatalog
    {
        /// <summary>Default &lt;CareFixes casualtysettle&gt; for the casualty spec's check (seconds).</summary>
        private const float CasualtySettle = 20f;
        /// <summary>Default &lt;IncidentFixes salvagetime&gt; for the enemy-vessel spec's check (seconds).</summary>
        private const float SalvageTime = 600f;
        /// <summary>2.22.5: default &lt;IncidentFixes recoverydeadline&gt; for the recovery spec's check (seconds).</summary>
        private const float RecoveryDeadline = 600f;
        /// <summary>2.22.5: default &lt;IncidentFixes cluehorizon&gt; for the clue spec's check (seconds).</summary>
        private const float ClueHorizon = 600f;
        /// <summary>2.22.6: default &lt;CareFixes coverwait&gt; for the outside rescue run's check (seconds).</summary>
        private const float CoverWait = 60f;

        /// <summary>
        /// Every spec: its name, its validation (null or empty: fine), its states, edges and ignore entries, and (2.22.10, K1)
        /// its document for the generated diagrams (tools/replay machines --diagrams).
        /// </summary>
        public static IEnumerable<(string Name, Func<string> Validate, int States, int Edges, int Ignored, Func<MachineDoc> Doc)> All()
        {
            yield return Entry(CasualtyMachine.Build(CasualtySettle));
            yield return Entry(IncidentMachine.EnemyVessel(SalvageTime));
            yield return Entry(IncidentMachine.Breach());
            yield return Entry(IncidentMachine.Fire());
            yield return Entry(ShipModeMachine.Spec());
            yield return Entry(LeaseMirror.Spec());
            // 2.22.5 (C0, SPEC-2.22.5 §4.4): recovery (K2) and the clue machine (K4); the escort and warden mirrors (the 2.22.4
            // cut item 1, ROADMAP §3.9; K3). 7 → 11.
            yield return Entry(RecoveryMachine.Spec(RecoveryDeadline));
            yield return Entry(ClueMachine.Spec(ClueHorizon));
            yield return Entry(EscortMirror.Spec());
            yield return Entry(WardenMirror.Spec());
            // 2.22.6 (C0, SPEC-2.22.6 §4.1, A2): the casualty incident (K1's feed) and the outside rescue run (K3). 11 → 13.
            yield return Entry(IncidentMachine.Casualty());
            yield return Entry(RescueRunMachine.Spec(CoverWait));
            // 2.22.10 (C0, SPEC-2.22.10 §3.3, §4.1): the departure machine (K3's driver), with the default recall wait. 13 → 14.
            yield return Entry(DepartureMachine.Spec(Hysteresis.DepartureRecallWait));
            // 2.23.0 (K2): the station under attack. 14 → 15. 2.27.0: without the crew member's (Roster.Held.cs), 14.
            yield return Entry(StationDefenceMachine.Spec());
        }

        /// <summary>The spec's problem (null: it holds), by every rule of §3.1 (MachineSpec.Validate).</summary>
        public static string Problem<S, E>(MachineSpec<S, E> spec) where S : struct, Enum where E : struct, Enum =>
            spec == null ? "狀態機：沒有規格" : spec.Validate();

        /// <summary>One catalog row of a spec.</summary>
        private static (string Name, Func<string> Validate, int States, int Edges, int Ignored, Func<MachineDoc> Doc) Entry<S, E>(MachineSpec<S, E> spec)
            where S : struct, Enum where E : struct, Enum =>
            (spec.Name, () => Problem(spec), spec.States.Count(), spec.Edges.Count(), spec.IgnoreCount, spec.Doc);
    }
}
