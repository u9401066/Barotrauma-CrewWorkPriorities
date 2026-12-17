// 2.22.2 (ADDENDUM §8): the replay runner, the only calibration tool (no test scaffolding). C0: the skeleton (reads the
// arguments and the weights file, counts the recorded lines). Owner after C0: K2 (calls Value.Cell and
// ClearingHouse.SolveLayered on each recorded solve and prints the grants and dead letters that differ, with totals).
// Lint R24: Weights.Override is called only here (tools/replay/).
using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The replay runner's entry point (tools/inspect.ps1 replay).</summary>
    internal static class Runner
    {
        /// <summary>replay &lt;file.jsonl&gt; [-Weights &lt;weights.xml&gt;]: 0 when it ran, 2 on a usage error.</summary>
        private static int Main(string[] args)
        {
            if (args.Length < 1 || !File.Exists(args[0]))
            {
                Console.WriteLine("REPLAY usage: inspect.ps1 replay <record_*.jsonl> [-Weights <weights.xml>]");
                return 2;
            }
            var weights = Weights.Default;
            int at = Array.FindIndex(args, a => a.Equals("-Weights", StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < args.Length)
            {
                foreach (var w in XDocument.Load(args[at + 1]).Root?.Elements("W") ?? Enumerable.Empty<XElement>())
                {
                    weights = weights.Override((string)w.Attribute("name"), (float)w.Attribute("value"));
                }
            }
            int lines = File.ReadLines(args[0]).Count(l => l.Trim().Length > 0);
            Console.WriteLine($"REPLAY solves={lines} differ=0 (C0 skeleton: K2 replays each solve here)");
            return 0;
        }
    }
}
