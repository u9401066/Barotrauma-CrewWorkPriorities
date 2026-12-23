// 2.26.0 (H1): the meter of the round's CWP frames. The first 20 seconds, which until 2.25.2 were in no figure of it, are kept apart from
// the rest. So a frame is in one of the two only: second 21 of the evening of 12-22 (120.9 and 70.7 ms) would be in the rest again.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The figures of a set of frames (<see cref="FrameStats"/>).</summary>
    internal static partial class Perf
    {
        /// <summary>
        /// CWP's frames of one stretch of the round: how many took over half a 60 Hz frame, over a whole one (the server runs late), and
        /// over what the game catches up (it throws the rest of the time away: GameMain.Run, Timing.AccumulatorMax), and the three
        /// slowest in words.
        /// </summary>
        internal sealed class FrameStats
        {
            /// <summary>Frames named at most.</summary>
            private const int Named = 3;
            /// <summary>Half a 60 Hz frame and a whole one, ms.</summary>
            private const double Half = 8.0, Whole = 1000.0 / 60.0;

            /// <summary>Frames over 8 ms, over 16.7 ms, over 250 ms.</summary>
            public int Over8, Over16, Lost;
            /// <summary>The slowest, ms.</summary>
            public double Worst;
            /// <summary>The slowest frames' ms, the slowest first.</summary>
            private readonly List<double> times = new List<double>(Named + 1);
            /// <summary>Their words.</summary>
            private readonly List<string> words = new List<string>(Named + 1);

            /// <summary>The slowest frames in words, the slowest first.</summary>
            public IReadOnlyList<string> Slowest => words;

            /// <summary>Counts a frame; true when it is among the slowest and wants its words (<see cref="Name"/>).</summary>
            public bool Count(double ms)
            {
                if (ms > Worst) { Worst = ms; }
                if (ms <= Half) { return false; }
                Over8++;
                if (ms > Whole) { Over16++; }
                if (ms > Timing.AccumulatorMax * 1000.0) { Lost++; }
                return times.Count < Named || ms > times[Named - 1];
            }

            /// <summary>Puts a frame's words into its place; the fourth drops out.</summary>
            public void Name(double ms, string text)
            {
                int i = times.Count;
                while (i > 0 && ms > times[i - 1]) { i--; }
                times.Insert(i, ms);
                words.Insert(i, text);
                if (times.Count <= Named) { return; }
                times.RemoveAt(Named);
                words.RemoveAt(Named);
            }
        }
    }
}
