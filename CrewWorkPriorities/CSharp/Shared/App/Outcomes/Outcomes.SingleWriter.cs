// 2.22.8 C0 (SPEC-2.22.8 §3.10 C2, §10.2, §10.3); complete in C0 (integrator). Invariant I7 單一寫入者: a door or the reactor
// written by two different counted writers within a second (Board/Domains/DeviceWrites; a traversal press is not a writer).
// Each clash is one red audit line per device per minute; the RESULT line gets i7= (the distinct keys of the round).
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>I7 and its RESULT field.</summary>
    internal static partial class Outcomes
    {
        /// <summary>The " i7=N" field of [CWP RESULT]: the round's distinct I7 violations.</summary>
        internal static string SingleWriterResultFields() =>
            " i7=" + (violated.TryGetValue("I7", out var keys) ? keys.Count : 0).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>I7 單一寫入者 (design §3.4, SPEC-2.22.8 §3.10): one writer per declared device at a time.</summary>
        private sealed class SingleWriterMonitor : InvariantMonitor
        {
            /// <summary>The clashes read this check (scratch, reused).</summary>
            private readonly List<WriteClash> clashes = new List<WriteClash>();
            /// <summary>DeviceWrites.Recorded at the last check.</summary>
            private int seen;
            /// <summary>Writes recorded since the last check.</summary>
            private int inputs;

            /// <summary>"I7".</summary>
            public override string Id => "I7";

            /// <summary>"單一寫入者".</summary>
            public override string Words => "單一寫入者";

            /// <summary>The writes since the last check.</summary>
            public override int Inputs => inputs;

            /// <summary>Every clash DeviceWrites saw since the last check, keyed per device per minute.</summary>
            public override int Check(double now, List<Violation> into)
            {
                int recorded = DeviceWrites.Recorded;
                inputs = recorded >= seen ? recorded - seen : recorded;
                seen = recorded;
                clashes.Clear();
                DeviceWrites.Drain(clashes);
                foreach (var c in clashes)
                {
                    into.Add(new Violation(Id, $"I7:{c.Device}:{(int)(c.At / 60.0)}",
                        $"I7 {c.Name}#{c.Device} 一秒內被兩個寫入者改（{c.Domain}）：{c.First} → {c.Second}", WorkClass.Ship, Audit.Mechanism.Domains));
                }
                return inputs;
            }

            /// <summary>Round start: the device records start again.</summary>
            public override void Reset()
            {
                DeviceWrites.Reset();
                clashes.Clear();
                seen = 0;
                inputs = 0;
            }
        }
    }
}
