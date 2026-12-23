// 2.22.9 (K4, SPEC-2.22.9 §3.5, §10.2; D-9.1, D2 met): OldPathMeter is deleted with P1/P2. What it counted as "P3 共用" (the
// Rank raise, A3's forced repair and the A2 Dispatch half, all while the board decides the duties) and the A2 seal safety
// (SealGuard) are still counted here, once per whole second (the decision points run in vanilla's priority patches, per bot
// per objective several times a second: a unit, not an estimate), and named on the existing 損管 round line.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The shared damage rules' seconds (2.22.9): the rules the board's duties still lean on, and the A2 seal safety.</summary>
    internal static partial class Dispatch
    {
        /// <summary>Seconds in which a shared rule (Rank raise, A3 forced repair, the A2 Dispatch half) decided something.</summary>
        internal static int SharedSeconds { get => Mine.SharedSeconds; private set => Mine.SharedSeconds = value; }
        /// <summary>Seconds in which the A2 seal safety (SealGuard) kept an allotted welder sealing.</summary>
        internal static int SealSafetySeconds { get => Mine.SealSafetySeconds; private set => Mine.SealSafetySeconds = value; }

        /// <summary>The whole second each counter last counted (-1: not yet this round).</summary>
        private static ref long sharedAt => ref Mine.sharedAt;
        private static ref long sealSafetyAt => ref Mine.sealSafetyAt;

        /// <summary>A shared rule decided something (counted once per second; no allocation: called from the priority patches).</summary>
        internal static void NoteShared()
        {
            long second = (long)GameClock.Now;
            if (second == sharedAt) { return; }
            sharedAt = second;
            SharedSeconds++;
        }

        /// <summary>The A2 seal safety kept a welder sealing (counted once per second).</summary>
        internal static void NoteSealSafety()
        {
            long second = (long)GameClock.Now;
            if (second == sealSafetyAt) { return; }
            sealSafetyAt = second;
            SealSafetySeconds++;
        }

        /// <summary>The 損管 line's shared part 「共用規則 n 秒、A2 封洞安全 s 秒」 ("" when both are 0).</summary>
        private static string SharedLine() =>
            SharedSeconds == 0 && SealSafetySeconds == 0 ? "" : $"共用規則 {SharedSeconds} 秒、A2 封洞安全 {SealSafetySeconds} 秒";

        /// <summary>The ASCII fields of the [CWP RESULT] line: " shared=n sealsafety=s" (replaces 2.22.4's oldpath=).</summary>
        internal static string SharedFields() => $" shared={SharedSeconds} sealsafety={SealSafetySeconds}";

        /// <summary>Round start: both counts back to zero (Dispatch's reset, via ResetActuate).</summary>
        private static void ResetShared()
        {
            SharedSeconds = SealSafetySeconds = 0;
            sharedAt = sealSafetyAt = -1;
        }
    }
}
