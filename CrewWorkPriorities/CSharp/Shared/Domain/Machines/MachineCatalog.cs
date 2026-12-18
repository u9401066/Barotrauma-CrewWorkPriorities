// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (escort/warden mirrors if cut item 1 ships). Pure.
// The static machine checker's list: tools/replay's "machines" mode (inspect.ps1 machines, check-all) validates every spec
// here and prints "MACHINES specs=N states=S edges=E ignored=I problems=P"; cwp_board check's group 狀態機 asks it at runtime.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Every machine spec of the mod, built with the parameters the game uses by default (the casualty settle time, the
    /// salvage time), so no spec escapes the checker (inspect rule CWP103, K2: every Tracked is built from a factory here).
    /// </summary>
    internal static class MachineCatalog
    {
        /// <summary>Default &lt;CareFixes casualtysettle&gt; for the casualty spec's check (seconds).</summary>
        private const float CasualtySettle = 20f;
        /// <summary>Default &lt;IncidentFixes salvagetime&gt; for the enemy-vessel spec's check (seconds).</summary>
        private const float SalvageTime = 600f;

        /// <summary>Every spec: its name, its validation (null or empty: fine), and its states, edges and ignore entries.</summary>
        public static IEnumerable<(string Name, Func<string> Validate, int States, int Edges, int Ignored)> All()
        {
            yield return Entry(CasualtyMachine.Build(CasualtySettle));
            yield return Entry(IncidentMachine.EnemyVessel(SalvageTime));
            yield return Entry(IncidentMachine.Breach());
            yield return Entry(IncidentMachine.Fire());
            yield return Entry(ShipModeMachine.Spec());
            yield return Entry(BotMachine.Spec());
            yield return Entry(LeaseMirror.Spec());
        }

        /// <summary>One catalog row of a spec.</summary>
        private static (string Name, Func<string> Validate, int States, int Edges, int Ignored) Entry<S, E>(MachineSpec<S, E> spec)
            where S : struct, Enum where E : struct, Enum =>
            (spec.Name, spec.Validate, spec.States.Count(), spec.Edges.Count(), spec.IgnoreCount);
    }
}
