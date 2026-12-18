// contract 2.22.4 C0 (SPEC-2.22.4 §3.6, §4.3); filled by K1: the jobs are stepped by the frame driver in the frame's headroom
// under <RuntimeFixes framecap>, each at most its own ms a frame (<RuntimeFixes slicedms> when it names none), one pass per
// Add; a pass longer than its freshness window counts as stale (round line). Deterministic: no Random (lint R32).
// Idea only (no code copied): amortised updates in R. Nystrom, Game Programming Patterns, "Update Method" (Ref R39).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The spread jobs (2.22.4 §3.6): big scans (ItemScan, the departure check, the readiness list, the medical report, the
    /// empties survey) as stepped enumerators, one MoveNext slice at a time, each with its own ms budget per frame, run by the
    /// frame driver only in the headroom under the frame cap, in turn (the job that waited longest first). A job only reads:
    /// what it found is applied by its owner at its next safe point (a module beat, a phase).
    /// </summary>
    internal static class Spread
    {
        /// <summary>The most jobs at once (more is a programming error: the extra one is refused and said).</summary>
        private const int Capacity = 8;
        /// <summary>The freshness window when the owner names none (s): the item scan's.</summary>
        private const double DefaultFresh = 2.0;
        /// <summary>
        /// 2.22.4 review (runtime-4): a gap this long (game s) between two frames that stepped the jobs (the slicer switched
        /// off, CWP gated or the driver stopped) drops every pass in progress: what they read before the gap is old.
        /// </summary>
        private const double ResumeGap = 0.5;

        /// <summary>Each job's name (null: free slot).</summary>
        private static readonly string[] names = new string[Capacity];
        /// <summary>Each job's pass in progress.</summary>
        private static readonly IEnumerator[] passes = new IEnumerator[Capacity];
        /// <summary>Each job's ms per frame (0: &lt;RuntimeFixes slicedms&gt;).</summary>
        private static readonly float[] budgets = new float[Capacity];
        /// <summary>Each job's freshness window (s).</summary>
        private static readonly double[] fresh = new double[Capacity];
        /// <summary>Game seconds each pass started.</summary>
        private static readonly double[] started = new double[Capacity];
        /// <summary>Each job's Perf slot (its owner's: the job's time counts where the old synchronous call's did).</summary>
        private static readonly Perf.Slot[] slots = new Perf.Slot[Capacity];
        /// <summary>The round's stale passes by job name.</summary>
        private static readonly Dictionary<string, int> stale = new Dictionary<string, int>();
        /// <summary>The round's finished passes by job name.</summary>
        private static readonly Dictionary<string, int> done = new Dictionary<string, int>();
        /// <summary>Where the next frame's turn starts (round robin).</summary>
        private static int turn;
        /// <summary>Game seconds of the last frame that stepped the jobs (NaN: none this round).</summary>
        private static double lastStep = double.NaN;
        /// <summary>Milliseconds per stopwatch tick.</summary>
        private static readonly double msPerTick = 1000.0 / Stopwatch.Frequency;

        /// <summary>The jobs are stepped by the frame driver now (&lt;RuntimeFixes slicer&gt; on and the driver alive): owners start passes as jobs.</summary>
        internal static bool Active => Fixes.RuntimeSlicer.On && FrameDriver.Alive;

        /// <summary>Adds (or replaces) the job <paramref name="name"/>: a new pass is <paramref name="job"/>(), stepped at most <paramref name="msPerFrame"/> ms a frame.</summary>
        public static void Add(string name, Func<IEnumerator> job, float msPerFrame) => Add(name, job, msPerFrame, DefaultFresh);

        /// <summary>
        /// Adds (or replaces) the job <paramref name="name"/> with a freshness window: a pass that takes longer than
        /// <paramref name="freshSeconds"/> game seconds is counted stale. <paramref name="msPerFrame"/> 0: &lt;RuntimeFixes slicedms&gt;.
        /// </summary>
        internal static void Add(string name, Func<IEnumerator> job, float msPerFrame, double freshSeconds)
        {
            if (string.IsNullOrEmpty(name) || job == null) { return; }
            int i = IndexOf(name);
            if (i < 0) { i = IndexOf(null); }
            if (i < 0)
            {
                ModLog.Error("Spread.Add", new InvalidOperationException($"分格工作超過 {Capacity} 個，「{name}」沒有加入"));
                return;
            }
            IEnumerator pass;
            try { pass = job(); }
            catch (Exception e) { ModLog.Error($"Spread.Add {name}", e); return; }
            names[i] = name;
            passes[i] = pass;
            budgets[i] = msPerFrame;
            fresh[i] = freshSeconds > 0 ? freshSeconds : DefaultFresh;
            started[i] = Barotrauma.Timing.TotalTime;
            slots[i] = Perf.Of(name);
        }

        /// <summary>A pass of the job <paramref name="name"/> is in progress.</summary>
        internal static bool Running(string name) => name != null && IndexOf(name) >= 0;

        /// <summary>Drops the job <paramref name="name"/>'s pass in progress (its owner no longer needs it).</summary>
        internal static void Drop(string name)
        {
            int i = name == null ? -1 : IndexOf(name);
            if (i >= 0) { Free(i); }
        }

        /// <summary>This round's passes of <paramref name="name"/> that took longer than their freshness window.</summary>
        public static int Stale(string name) => name != null && stale.TryGetValue(name, out int n) ? n : 0;

        /// <summary>This round's stale passes, all jobs, and the job with the most (null: none).</summary>
        internal static (int Count, string Worst) StaleTotal()
        {
            int total = 0, most = 0;
            string worst = null;
            foreach (var pair in stale)
            {
                total += pair.Value;
                if (pair.Value > most) { most = pair.Value; worst = pair.Key; }
            }
            return (total, worst);
        }

        /// <summary>This round's finished passes of <paramref name="name"/>.</summary>
        internal static int Done(string name) => name != null && done.TryGetValue(name, out int n) ? n : 0;

        /// <summary>
        /// One frame's turn (the frame driver, after its phase): the jobs in turn, each for at most its ms, while the frame's
        /// CWP time is under &lt;RuntimeFixes framecap&gt;. A pass that ends is counted (and stale when it took longer than its
        /// window); one that throws is dropped and said. No allocation here.
        /// </summary>
        internal static void Step(double now)
        {
            if (!double.IsNaN(lastStep) && (now < lastStep || now - lastStep > ResumeGap)) { DropAll(); }
            lastStep = now;
            double cap = Fixes.FrameCap.Value;
            for (int n = 0; n < Capacity; n++)
            {
                int i = (turn + n) % Capacity;
                if (names[i] == null) { continue; }
                if (Perf.FrameMark.ElapsedMs >= cap) { break; }
                StepJob(i, now);
            }
            turn = (turn + 1) % Capacity;
        }

        /// <summary>Steps one job for its slice: MoveNext until the pass ends or the slice's ms are used.</summary>
        private static void StepJob(int i, double now)
        {
            double budget = budgets[i] > 0f ? budgets[i] : Fixes.SlicedMs.Value;
            var slot = slots[i];
            long begin = Perf.Begin();
            bool more = true;
            try
            {
                do { more = passes[i].MoveNext(); }
                while (more && (Stopwatch.GetTimestamp() - begin) * msPerTick < budget);
            }
            catch (Exception e)
            {
                more = false;
                ModLog.Error($"分格工作「{names[i]}」", e);
            }
            finally { Perf.End(slot, begin); }
            if (more) { return; }
            string name = names[i];
            done[name] = Done(name) + 1;
            if (now - started[i] > fresh[i]) { stale[name] = Stale(name) + 1; }
            Free(i);
        }

        /// <summary>
        /// 2.22.4 review (runtime-4): the jobs were not stepped for a while: every pass in progress is dropped and counted
        /// stale, so its owner starts a fresh one (a departure check or medical look read before the gap is never reported
        /// with the finish time as its age).
        /// </summary>
        private static void DropAll()
        {
            for (int i = 0; i < Capacity; i++)
            {
                if (names[i] == null) { continue; }
                stale[names[i]] = Stale(names[i]) + 1;
                Free(i);
            }
        }

        /// <summary>The slot of the job <paramref name="name"/> (-1: none; null finds a free slot).</summary>
        private static int IndexOf(string name)
        {
            for (int i = 0; i < Capacity; i++)
            {
                if (names[i] == name) { return i; }
            }
            return -1;
        }

        /// <summary>Empties slot <paramref name="i"/>.</summary>
        private static void Free(int i)
        {
            names[i] = null;
            passes[i] = null;
            slots[i] = null;
        }

        /// <summary>Round start: no pass carried over, the counts from zero.</summary>
        internal static void Reset()
        {
            for (int i = 0; i < Capacity; i++) { Free(i); }
            stale.Clear();
            done.Clear();
            turn = 0;
            lastStep = double.NaN;
        }
    }
}
