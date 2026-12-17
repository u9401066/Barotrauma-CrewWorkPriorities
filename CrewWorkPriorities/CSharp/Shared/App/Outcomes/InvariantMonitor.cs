// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants (I1, I2, I5 derive from it in this folder).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 不變式監視器 (2.22 design §3.4): one invariant checked once a second in a real round. It only reads (the ledger, the
    /// leases, the tracked machines, the device writes) and adds what it finds to the list; the runner in
    /// Outcomes.Invariants.cs prints each key once per round through the audit, counts them for the round report and
    /// records what each monitor looked at (Audit.Watched). It never changes what a bot does.
    /// </summary>
    internal abstract class InvariantMonitor
    {
        /// <summary>The invariant ("I1").</summary>
        public abstract string Id { get; }

        /// <summary>What it checks, in a few Traditional Chinese words for the round report ("時鐘有主").</summary>
        public abstract string Words { get; }

        /// <summary>Checks the invariant at <paramref name="now"/>, adds every case that breaks it, and returns how many cases it looked at.</summary>
        public abstract int Check(double now, List<Violation> into);

        /// <summary>Round start: forgets what it remembers (default: nothing).</summary>
        public virtual void Reset() { }
    }
}
