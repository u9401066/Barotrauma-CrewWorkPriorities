// contract 2.22.4 C0 (SPEC-2.22.4 §4.3, §11 T1-T3, T7). Owner after fan-out: K1 (the per-frame sum of CWP top-level time,
// the 20 s warm-up, the board = phase 5 + phase 6 figures). Nested in Perf because a Perf.*.cs file must declare Perf
// (the structure rule); callers write Perf.FrameMark. C0 is inert: Open/Close count nothing.
namespace CrewWorkPriorities
{
    /// <summary>The frame mark: CWP's own time per engine frame (2.22.4 §11).</summary>
    internal static partial class Perf
    {
        /// <summary>
        /// CWP's time in one engine frame (2.22.4 §11 T1): opened at the top of <see cref="FrameDriver.Frame"/> and of the
        /// Heartbeat's CWP part, closed at their end; nesting-safe; sampled patches are left out (APPROX A24).
        /// </summary>
        internal static class FrameMark
        {
            /// <summary>Opens a measured span of this frame. C0: nothing (K1).</summary>
            public static void Open()
            {
            }

            /// <summary>Closes the span <see cref="Open"/> opened. C0: nothing (K1).</summary>
            public static void Close()
            {
            }

            /// <summary>The round's slowest CWP frame after the warm-up, ms (RESULT frame_max).</summary>
            public static double WorstMs => 0.0;

            /// <summary>The round's CWP frames over 8 ms after the warm-up (RESULT frame_slow).</summary>
            public static int Slow => 0;

            /// <summary>The round's mean of phase 5 + phase 6 of the same second, ms (RESULT board_avg).</summary>
            public static double BoardAvgMs => 0.0;

            /// <summary>The round's largest phase 5 + phase 6 of the same second, ms (RESULT board_max).</summary>
            public static double BoardMaxMs => 0.0;
        }
    }
}
