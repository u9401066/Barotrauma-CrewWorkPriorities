// 2.22.0 P3: invariant I2 on the tracked state machines (design §1.3, §3.3, §3.4), once a second and read-only.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The I2 monitor (有進展或交出) on every tracked state machine.</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// I2 有進展或交出: a run of a tracked state machine (MachineWatch) that stays in a timed state more than
        /// <see cref="Grace"/> seconds past its timeout was not stepped by its owner (stuck half-way: the timeout's way out
        /// never taken); and a machine whose spec doesn't validate is one line per round. One red line per run and state per
        /// round, naming the machine as the mechanism.
        /// </summary>
        private sealed class ProgressMonitor : InvariantMonitor
        {
            /// <summary>Seconds past the timeout before a run counts as stuck (its owner steps once a second or so).</summary>
            private const double Grace = 2.0;

            /// <summary>This second's overdue runs (scratch, reused).</summary>
            private readonly List<MachineLate> late = new List<MachineLate>();
            /// <summary>The spec problems were looked at this round (they don't change within a round).</summary>
            private bool specsSeen;

            /// <summary>"I2".</summary>
            public override string Id => "I2";

            /// <summary>"有進展或交出".</summary>
            public override string Words => "有進展或交出";

            /// <summary>Checks every live run (and, once a round, every spec); returns how many runs and specs it looked at.</summary>
            public override int Check(double now, List<Violation> into)
            {
                int looked = 0;
                var machines = MachineWatch.All;
                foreach (var m in machines) { looked += m.Count; }
                if (!specsSeen)
                {
                    specsSeen = true;
                    looked += machines.Count;
                    foreach (var problem in MachineWatch.Problems())
                    {
                        into.Add(new Violation(Id, $"spec:{problem}", $"I2 狀態機的規格不合法：{problem}（這台機器的逾時保證不成立）", WorkClass.Support, "狀態機"));
                    }
                }
                late.Clear();
                MachineWatch.Overdue(now, late);
                foreach (var l in late)
                {
                    double over = l.For - l.Timeout;
                    if (over <= Grace) { continue; }
                    into.Add(new Violation(Id, $"{l.Machine}:{l.Key}:{l.State}",
                        $"I2 {l.Machine} {l.Who}：{l.State} 已 {l.For:0} 秒（上限 {l.Timeout:0} 秒），沒往下走也沒交出", WorkClass.Support, l.Machine));
                }
                return looked;
            }

            /// <summary>Round start: the specs are looked at again.</summary>
            public override void Reset()
            {
                late.Clear();
                specsSeen = false;
            }
        }
    }
}
