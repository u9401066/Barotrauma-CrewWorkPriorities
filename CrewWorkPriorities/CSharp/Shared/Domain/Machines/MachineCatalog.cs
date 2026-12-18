// contract 2.22.4 C0 (SPEC-2.22.4 §3.1, §4.2). Owner after fan-out: K2 (escort/warden mirrors if cut item 1 ships). Pure.
// The static machine checker's list: tools/replay's "machines" mode (inspect.ps1 machines, check-all) validates every spec
// here and prints "MACHINES specs=N states=S edges=E ignored=I problems=P"; cwp_board check's group 狀態機 asks it at runtime.
// 2.22.4 K2: Problem is the one validation every Tracked and the checker ask (rules 1-8, MachineSpec.Validate.cs). Until K3's
// ignore tables land (merge order K4 → K1 → K3 → K2, §7), the three incident specs that have no Ignore yet are checked
// without rule 6 and the one-Ground rule; the moment a spec has an Ignore the full rules apply (no integrator edit needed;
// the list is removed at settle).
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

        /// <summary>
        /// §7's local stub list: the incident specs whose ignore table is K3's. While such a spec has no Ignore at all it is
        /// checked without rule 6 and the one-Ground rule (MachineSpec.Validate(false)); with one, fully.
        /// </summary>
        private static readonly string[] AwaitingIgnores = { IncidentMachine.EnemyVesselName, IncidentMachine.BreachName, IncidentMachine.FireName };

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

        /// <summary>
        /// The spec's problem (null: it holds): every rule of §3.1, or without rule 6 and the one-Ground rule while the spec is
        /// one of the incident specs still waiting for its ignore table (<see cref="Awaiting"/>).
        /// </summary>
        public static string Problem<S, E>(MachineSpec<S, E> spec) where S : struct, Enum where E : struct, Enum =>
            spec == null ? "狀態機：沒有規格" : spec.Validate(strict: !Awaiting(spec));

        /// <summary>The spec is an incident spec whose ignore table has not landed yet (it has no Ignore at all).</summary>
        public static bool Awaiting<S, E>(MachineSpec<S, E> spec) where S : struct, Enum where E : struct, Enum =>
            spec != null && spec.IgnoreCount == 0 && Array.IndexOf(AwaitingIgnores, spec.Name) >= 0;

        /// <summary>The names of the catalog's specs checked without rule 6 for now (the checker prints them as a note).</summary>
        public static List<string> AwaitingNames()
        {
            var names = new List<string>();
            if (Awaiting(IncidentMachine.EnemyVessel(SalvageTime))) { names.Add(IncidentMachine.EnemyVesselName); }
            if (Awaiting(IncidentMachine.Breach())) { names.Add(IncidentMachine.BreachName); }
            if (Awaiting(IncidentMachine.Fire())) { names.Add(IncidentMachine.FireName); }
            return names;
        }

        /// <summary>One catalog row of a spec.</summary>
        private static (string Name, Func<string> Validate, int States, int Edges, int Ignored) Entry<S, E>(MachineSpec<S, E> spec)
            where S : struct, Enum where E : struct, Enum =>
            (spec.Name, () => Problem(spec), spec.States.Count(), spec.Edges.Count(), spec.IgnoreCount);
    }
}
