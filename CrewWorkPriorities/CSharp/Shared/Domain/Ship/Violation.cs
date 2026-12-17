// contract 2.22.0 (base commit). Owner after fan-out: P3 invariants. Pure: BCL only, no game type.
namespace CrewWorkPriorities
{
    /// <summary>
    /// One broken invariant found by an in-game monitor (2.22 design §1.3, §3.4): which invariant, a key that makes it
    /// one line per round, the line itself and the mechanism that acted. The monitors in App/Outcomes produce these;
    /// the runner prints each key once per round and counts them for the round report.
    /// </summary>
    internal readonly struct Violation
    {
        /// <summary>The invariant ("I1", "I2", "I5").</summary>
        public readonly string Id;
        /// <summary>What makes it one case (a countdown's stock id, a machine and its bot): printed once per key per round.</summary>
        public readonly string Key;
        /// <summary>The line, in Traditional Chinese, without the tag ("反應堆機房 38 秒後致命水壓：沒人扛、也沒說（最近空閒：Jina 12 秒）").</summary>
        public readonly string Line;
        /// <summary>How much the case matters (a Life or Ship countdown, a lease's class).</summary>
        public readonly WorkClass Class;
        /// <summary>The mechanism that acted or should have (Audit.Mechanism words; the domain for a ledger countdown).</summary>
        public readonly string Mechanism;

        /// <summary>Builds a violation.</summary>
        public Violation(string id, string key, string line, WorkClass cls, string mechanism)
        {
            Id = id ?? "";
            Key = key ?? "";
            Line = line ?? "";
            Class = cls;
            Mechanism = mechanism ?? "";
        }
    }
}
