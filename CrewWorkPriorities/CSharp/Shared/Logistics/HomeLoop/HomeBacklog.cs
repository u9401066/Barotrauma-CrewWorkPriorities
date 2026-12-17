// 2.22.1 P1 home loop. The sources register from their owners' Register() or Reset (P1: the home jobs, from HomeLoop.Reset;
// P4: the 2.20.7 errand features' counters; P2: the open requests; P3: the closable gaps and the decon bin). The live check
// reads Faults.
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The home backlog (SPEC §3.4): how much home work is left, counted from every source, so the loop knows when the
    /// crew may rest and monitor I9 knows when an idle bot is a waste. The home jobs on the board count themselves; the
    /// errand features that still pick their own bots (2.20.7) register a counter here.
    /// </summary>
    internal static class HomeBacklog
    {
        /// <summary>The registered sources: a name for the console and how many jobs it has left now.</summary>
        private static readonly List<(string Name, Func<int> Count)> sources = new List<(string, Func<int>)>();
        /// <summary>The sources that threw in the last <see cref="Counts"/> (the live check names them).</summary>
        private static readonly List<string> faults = new List<string>();

        /// <summary>The sources that threw in the last count (empty: every source answered).</summary>
        internal static IReadOnlyList<string> Faults => faults;

        /// <summary>How many sources are registered.</summary>
        internal static int Sources => sources.Count;

        /// <summary>Registers a source (once, at start-up; the same name again replaces it).</summary>
        public static void Register(string name, Func<int> count)
        {
            if (string.IsNullOrEmpty(name) || count == null) { return; }
            sources.RemoveAll(s => s.Name == name);
            sources.Add((name, count));
        }

        /// <summary>Every source's count now (a source that throws counts 0 and is named in the error log once per call).</summary>
        public static IReadOnlyList<(string Name, int Count)> Counts()
        {
            var list = new List<(string, int)>(sources.Count);
            faults.Clear();
            foreach (var (name, count) in sources)
            {
                int n;
                try { n = Math.Max(0, count()); }
                catch (Exception e)
                {
                    ModLog.Error($"母港待辦：{name}", e);
                    faults.Add(name);
                    n = 0;
                }
                list.Add((name, n));
            }
            return list;
        }

        /// <summary>The total left (the home jobs on the board are one source among the others).</summary>
        public static int Total() => Counts().Sum(c => c.Count);

        /// <summary>"補庫存 3、哨站收納 5" (only the sources with work left; "沒有" when none).</summary>
        public static string Words()
        {
            var left = Counts().Where(c => c.Count > 0).Select(c => $"{c.Name} {c.Count}").ToList();
            return left.Count == 0 ? "沒有" : string.Join("、", left);
        }
    }
}
