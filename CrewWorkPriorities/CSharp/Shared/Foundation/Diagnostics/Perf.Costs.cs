// 2.26.0 (H1): why a call took long. A clock says how long, not why: the husk module's 30.5 ms of 12-22 had no husk aboard. Each
// timed call also keeps what of it was compiling (a method's first run, on the game's thread) and waiting for the garbage
// collector, and how much it allocated.
using System;
using System.Runtime;

namespace CrewWorkPriorities
{
    /// <summary>The cost beside the clock (<see cref="Cost"/>), and the calls that began and have not ended.</summary>
    internal static partial class Perf
    {
        /// <summary>What a stretch of time on this thread held besides work: pauses and compiling (TimeSpan ticks), and bytes allocated.</summary>
        internal struct Cost
        {
            /// <summary>Waiting for the garbage collector, compiling (both in TimeSpan ticks), and bytes allocated.</summary>
            public long Pause, Jit, Bytes;

            /// <summary>The three counters as they stand.</summary>
            public static Cost Now() => new Cost
            {
                Pause = GC.GetTotalPauseDuration().Ticks,
                Jit = JitInfo.GetCompilationTime(currentThread: true).Ticks,
                Bytes = GC.GetAllocatedBytesForCurrentThread(),
            };

            /// <summary>What came on top since <paramref name="then"/> (the counters only grow).</summary>
            public static Cost Since(in Cost then) => new Cost
            {
                Pause = GC.GetTotalPauseDuration().Ticks - then.Pause,
                Jit = JitInfo.GetCompilationTime(currentThread: true).Ticks - then.Jit,
                Bytes = GC.GetAllocatedBytesForCurrentThread() - then.Bytes,
            };

            /// <summary>With <paramref name="other"/>.</summary>
            public void Add(in Cost other)
            {
                Pause += other.Pause;
                Jit += other.Jit;
                Bytes += other.Bytes;
            }

            /// <summary>Without <paramref name="other"/> (never below nothing).</summary>
            public void Take(in Cost other)
            {
                Pause = Math.Max(0L, Pause - other.Pause);
                Jit = Math.Max(0L, Jit - other.Jit);
                Bytes = Math.Max(0L, Bytes - other.Bytes);
            }

            /// <summary>The pauses, ms.</summary>
            public double PauseMs => Pause / (double)TimeSpan.TicksPerMillisecond;
            /// <summary>The compiling, ms.</summary>
            public double JitMs => Jit / (double)TimeSpan.TicksPerMillisecond;
        }

        /// <summary>Calls open at once at most (deeper than CWP nests them).</summary>
        private const int OpenCap = 32;
        /// <summary>The calls that began and have not ended: their timestamps, and the counters then.</summary>
        private static readonly long[] openAt = new long[OpenCap];
        private static readonly Cost[] openCost = new Cost[OpenCap];
        /// <summary>How many are open.</summary>
        private static int open;

        /// <summary>A call begins.</summary>
        private static void Open(long at)
        {
            int i = open < OpenCap ? open : 0;
            openAt[i] = at;
            openCost[i] = Cost.Now();
            open = i + 1;
        }

        /// <summary>
        /// The call that began at <paramref name="started"/> ends: its cost. Whatever began after it and never ended (an exception
        /// between the two) is dropped with it; a call that isn't there any more cost nothing.
        /// </summary>
        private static Cost Shut(long started)
        {
            for (int i = open - 1; i >= 0; i--)
            {
                if (openAt[i] != started) { continue; }
                open = i;
                return Cost.Since(openCost[i]);
            }
            return default;
        }
    }
}
