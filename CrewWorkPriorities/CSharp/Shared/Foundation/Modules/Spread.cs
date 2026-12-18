// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3). Owner after fan-out: K1 (stepping the jobs in the frame's headroom, their
// per-frame budget <RuntimeFixes slicedms>, the stale count). C0 is inert: Add only records the job, nothing steps it.
using System;
using System.Collections;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The spread jobs (2.22.4 §3.6): big scans (ItemScan, the departure check, the medical report, the empties plan) as
    /// stepped enumerators, one MoveNext slice at a time, each with its own ms budget per frame, run by the frame driver only
    /// in the headroom under the frame cap.
    /// </summary>
    internal static class Spread
    {
        /// <summary>The live job factory of each name (one live job per name).</summary>
        private static readonly Dictionary<string, (Func<IEnumerator> Job, float Ms)> jobs = new Dictionary<string, (Func<IEnumerator>, float)>();

        /// <summary>Adds (or replaces) the job <paramref name="name"/>: a new pass is <paramref name="job"/>(), stepped at most <paramref name="msPerFrame"/> ms a frame.</summary>
        public static void Add(string name, Func<IEnumerator> job, float msPerFrame)
        {
            if (string.IsNullOrEmpty(name) || job == null) { return; }
            jobs[name] = (job, msPerFrame);
        }

        /// <summary>This round's passes of <paramref name="name"/> that took longer than their freshness window. C0: 0 (K1).</summary>
        public static int Stale(string name) => 0;
    }
}
