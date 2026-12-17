// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants. Connected by the base: Outcomes.Tick runs
// WatchInvariants, Outcomes.Reset calls ResetInvariants, Outcomes.Register registers InvariantReport.
// TODO(P3): add I1 (the ledger's countdowns, Basis Known), I2 (MachineWatch.Overdue, the leases' progress) and I5
// (Actuate's writes against PlayerTouch) to Monitors; print through Audit with its own category; keep the counts.
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.22 invariant monitors' runner (design §3.4): once a second after the board's tick, each monitor in its own try;
    /// every violation key is printed once per round (through the audit), and the round report gets one line with the count
    /// per invariant ("不變式：I1 0、I2 0、I5 0").
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The monitors, in the order they run (stub until P3: none).</summary>
        private static readonly List<InvariantMonitor> Monitors = new List<InvariantMonitor>();
        /// <summary>This second's violations (scratch, reused).</summary>
        private static readonly List<Violation> violations = new List<Violation>();
        /// <summary>The round's violation keys per invariant ("I1" → keys).</summary>
        private static readonly Dictionary<string, HashSet<string>> violated = new Dictionary<string, HashSet<string>>();

        /// <summary>Once a second: every monitor, each in its own try; new keys counted (printing: P3).</summary>
        private static void WatchInvariants(double now)
        {
            foreach (var monitor in Monitors)
            {
                violations.Clear();
                int looked;
                try { looked = monitor.Check(now, violations); }
                catch (System.Exception e)
                {
                    ModLog.Error($"結果監看：不變式 {monitor.Id}", e);
                    continue;
                }
                Audit.Watched(Monitor, $"不變式 {monitor.Id}", looked);
                foreach (var v in violations)
                {
                    if (!violated.TryGetValue(v.Id, out var keys)) { violated[v.Id] = keys = new HashSet<string>(); }
                    keys.Add(v.Key);
                }
            }
        }

        /// <summary>The round report's line: the distinct violations per invariant (null: no monitor ran this round).</summary>
        private static string InvariantReport() =>
            Monitors.Count == 0 ? null : "不變式：" + string.Join("、", Monitors.Select(m => $"{m.Id} {(violated.TryGetValue(m.Id, out var k) ? k.Count : 0)}"));

        /// <summary>Round start: the monitors and the round's counts forget.</summary>
        private static void ResetInvariants()
        {
            violated.Clear();
            foreach (var monitor in Monitors) { monitor.Reset(); }
        }
    }
}
