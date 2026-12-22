// contract 2.22.0 (base commit), filled by P3 invariants. Connected by the base: Outcomes.Tick runs WatchInvariants,
// Outcomes.Reset calls ResetInvariants, Outcomes.Register registers InvariantReport. The monitors are in this folder:
// Outcomes.ClockOwner.cs (I1), Outcomes.Progress.cs (I2), Outcomes.PlayerFirst.cs (I5).
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The 2.22 invariant monitors' runner (design §3.4): once a second after the board's tick, each monitor in its own try;
    /// every violation key is printed once per round through the audit (【不變式】, red, naming the mechanism), and the round
    /// report gets one line with the count per invariant ("不變式：I1 0、I2 0、I5 0"), the [CWP RESULT] line their total.
    /// </summary>
    internal static partial class Outcomes
    {
        /// <summary>The monitors, in the order they run (built here: their constructors read nothing of another file).</summary>
        private static readonly List<InvariantMonitor> Monitors = new List<InvariantMonitor>
        {
            new ClockOwnerMonitor(),
            new ProgressMonitor(),
            new PlayerFirstMonitor(),
            // 2.22.1 母港自主: I6 on the home targets (庫存有路), I9 and I10 (在家不閒, 留船值班),
            // I11 and I12 (有求必應, 不拿玩家的東西).
            new HomeStockMonitor(),
            new HomeIdleMonitor(),
            new SubWatchMonitor(),
            new RequestAnsweredMonitor(),
            new PlayerThingsMonitor(),
            // 2.22.8 (C0, SPEC-2.22.8 §3.10): I7 單一寫入者 (doors and the reactor; Outcomes.SingleWriter.cs).
            new SingleWriterMonitor(),
            // 2.23.0 (K2): I13 應變順序, the order of answers at home (Outcomes.StationDefence.cs).
            new ResponseOrderMonitor(),
        };
        /// <summary>This second's violations (scratch, reused).</summary>
        private static readonly List<Violation> violations = new List<Violation>();
        /// <summary>The round's violation keys per invariant ("I1" → keys).</summary>
        private static readonly Dictionary<string, HashSet<string>> violated = new Dictionary<string, HashSet<string>>();
        /// <summary>The round's totals per invariant: cases looked at, and the inputs their sources had (for the self check).</summary>
        private static readonly Dictionary<string, (long Looked, long Inputs)> invariantTotals = new Dictionary<string, (long, long)>();
        /// <summary>Times the monitors ran this round (2.22.4 review: every 5 s, in turn with the other monitors).</summary>
        private static int invariantTicks;
        /// <summary>Game seconds the monitors last ran (−∞: not this round): "逾時未報" allows for the time since (Outcomes.Unreported).</summary>
        private static double invariantsAt = double.NegativeInfinity;

        /// <summary>Every 5 s (in turn): every monitor, each in its own try; a new key is one red audit line and one count.</summary>
        private static void WatchInvariants(double now)
        {
            invariantTicks++;
            invariantsAt = now;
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
                int inputs = monitor.Inputs < 0 ? looked : monitor.Inputs;
                Audit.Watched(Monitor, $"不變式 {monitor.Id}", looked, inputs);
                invariantTotals.TryGetValue(monitor.Id, out var total);
                invariantTotals[monitor.Id] = (total.Looked + looked, total.Inputs + inputs);
                foreach (var v in violations)
                {
                    if (!violated.TryGetValue(v.Id, out var keys)) { violated[v.Id] = keys = new HashSet<string>(); }
                    if (!keys.Add(v.Key)) { continue; }
                    Audit.Note(Audit.Category.Invariant, string.IsNullOrEmpty(v.Mechanism) ? Audit.Mechanism.Domains : v.Mechanism, $"{v.Id}:{v.Key}", v.Line);
                }
            }
        }

        /// <summary>The round report's line: the distinct violations per invariant (null: no monitor ran this round).</summary>
        private static string InvariantReport() =>
            Monitors.Count == 0 ? null : "不變式：" + string.Join("、", Monitors.Select(m => $"{m.Id} {(violated.TryGetValue(m.Id, out var k) ? k.Count : 0)}"));

        /// <summary>The distinct violations of every invariant this round (the "inv=" of [CWP RESULT]).</summary>
        private static int InvariantTotal() => violated.Values.Sum(k => k.Count);

        /// <summary>
        /// For the self check (DevTest.InvariantSmoke): each monitor's id, words and this round's cases looked at and inputs,
        /// and how many seconds the runner ran.
        /// </summary>
        internal static List<(string Id, string Words, long Looked, long Inputs)> InvariantTotals(out int ticks)
        {
            ticks = invariantTicks;
            var list = new List<(string, string, long, long)>();
            foreach (var m in Monitors)
            {
                invariantTotals.TryGetValue(m.Id, out var t);
                list.Add((m.Id, m.Words, t.Looked, t.Inputs));
            }
            return list;
        }

        /// <summary>Round start: the monitors and the round's counts forget.</summary>
        private static void ResetInvariants()
        {
            violated.Clear();
            invariantTotals.Clear();
            invariantTicks = 0;
            invariantsAt = double.NegativeInfinity;
            foreach (var monitor in Monitors) { monitor.Reset(); }
        }
    }
}
