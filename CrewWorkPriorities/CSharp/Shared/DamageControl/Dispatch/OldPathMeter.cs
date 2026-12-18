// 2.22.4 (K4, SPEC-2.22.4 §4.3, §10.2; the spec's Dispatch.Meter.cs, renamed because a Dispatch.*.cs file must declare
// Dispatch). The increments sit at each P1/P2 decision point (Dispatch.Rank, RepairRules A2/A3/A5-A6, Dispatch.Apply,
// Dispatch.Actuate); registered in ModuleList, its round line in Outcomes.Register, its field on the [CWP RESULT] line.
// The decision points in vanilla's priority patches run per bot per objective several times a second, so those five count
// seconds in which the path decided something (one per second at most: a unit, not an estimate); the other three count events.
// 2.22.4 review (paths-2): the Rank raise, A3, A5/A6 and the A2 Dispatch half also run on the default path (the actuator on:
// P3), where they are not P1 at all. They count as P1 only while the actuator is not running (Dispatch.Actuated false: <ActuatorFixes
// damage> off or the board's damage duty off); with it running they count in "P3 共用" instead, so the D2 evidence shows P1
// only when P1 ran. The A2 Dispatch half is P1 (SPEC §2.4/§12.2), not P2.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The old damage paths' meter (2.22.4 §10.2): how often each 2.17.1-2.20 path (P1, P2) still decided something this
    /// round, next to the board's own grants, so the next deletion (D2) is decided from numbers.
    /// </summary>
    internal static class OldPathMeter
    {
        /// <summary>Seconds in which a Rank raise was taken (P1).</summary>
        public static int RankRaise;
        /// <summary>Seconds in which A3 forced a repair nobody is skilled enough for (P1).</summary>
        public static int A3Force;
        /// <summary>Seconds in which an A5/A6 damage-control weight was applied (P1).</summary>
        public static int A56Weight;
        /// <summary>Seconds in which the A2 Dispatch half kept a seal job's welder sealing (P1).</summary>
        public static int A2Dispatch;
        /// <summary>Seconds in which the A2 SealGuard half kept an allotted welder sealing (a safety, still in use).</summary>
        public static int A2Seal;
        /// <summary>Jobs Dispatch gave on its own (no board grant: damageboard off).</summary>
        public static int DispatchOwn;
        /// <summary>Duty leases the actuator gave back to the old path (no objective of its own to run).</summary>
        public static int ActuatorFallback;
        /// <summary>Duty leases granted from the board's own offers and actuated (the reference count).</summary>
        public static int BoardGranted;
        /// <summary>
        /// Seconds in which one of the four P1 decision points decided something while the actuator ran (the default path
        /// shares them: not P1 use).
        /// </summary>
        public static int SharedP3;

        /// <summary>The whole second each per-second counter last counted (-1: not yet this round).</summary>
        private static long rankAt = -1, a3At = -1, a56At = -1, a2DispatchAt = -1, a2SealAt = -1, sharedAt = -1;

        /// <summary>P1 is the path deciding: the actuator is not running (the default path shares these decision points).</summary>
        private static bool P1Runs => !Dispatch.Actuated;

        /// <summary>A Rank raise was taken (P1, or the shared P3 count; once per second).</summary>
        internal static void NoteRank() { if (P1Runs) { PerSecond(ref rankAt, ref RankRaise); } else { PerSecond(ref sharedAt, ref SharedP3); } }

        /// <summary>A3 forced a repair (P1, or the shared P3 count; once per second).</summary>
        internal static void NoteA3() { if (P1Runs) { PerSecond(ref a3At, ref A3Force); } else { PerSecond(ref sharedAt, ref SharedP3); } }

        /// <summary>An A5/A6 weight was applied (P1, or the shared P3 count; once per second).</summary>
        internal static void NoteA56() { if (P1Runs) { PerSecond(ref a56At, ref A56Weight); } else { PerSecond(ref sharedAt, ref SharedP3); } }

        /// <summary>The A2 Dispatch half kept a welder sealing (P1, or the shared P3 count; once per second).</summary>
        internal static void NoteA2Dispatch()
        {
            if (P1Runs) { PerSecond(ref a2DispatchAt, ref A2Dispatch); } else { PerSecond(ref sharedAt, ref SharedP3); }
        }

        /// <summary>The A2 SealGuard half kept a welder sealing (counted once per second).</summary>
        internal static void NoteA2Seal() => PerSecond(ref a2SealAt, ref A2Seal);

        /// <summary>Dispatch gave a job on its own.</summary>
        internal static void NoteOwn() => DispatchOwn++;

        /// <summary>The actuator gave a duty lease back to the old path.</summary>
        internal static void NoteFallback() => ActuatorFallback++;

        /// <summary>A duty lease from the board's own offer was actuated.</summary>
        internal static void NoteGranted() => BoardGranted++;

        /// <summary>Counts once per whole second of game time (no allocation: called from the priority patches).</summary>
        private static void PerSecond(ref long at, ref int count)
        {
            long second = (long)Timing.TotalTime;
            if (second == at) { return; }
            at = second;
            count++;
        }

        /// <summary>
        /// "損管舊路徑：P1 Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、P2 Dispatch 自己派 f
        /// 次、執行器退回 g 次｜工作板授予 h 次、P3 共用 i 秒", written every round where the bots are simulated, zeros included (the zeros are the
        /// D2 evidence); "" elsewhere.
        /// </summary>
        public static string RoundLine() =>
            !Config.IsAuthority ? "" :
            $"損管舊路徑：P1 Rank 抬升 {RankRaise} 秒、A3 強修 {A3Force} 秒、A5/A6 權重 {A56Weight} 秒、A2 派工 {A2Dispatch} 秒（A2 封洞安全 {A2Seal} 秒，仍在用）、" +
            $"P2 Dispatch 自己派 {DispatchOwn} 次、執行器退回 {ActuatorFallback} 次｜工作板授予 {BoardGranted} 次、P3 共用 {SharedP3} 秒";

        /// <summary>The ASCII field of the [CWP RESULT] line: " oldpath=rank/a3/a56/a2d/a2s/own/fallback/granted/shared".</summary>
        public static string ResultFields() =>
            $" oldpath={RankRaise}/{A3Force}/{A56Weight}/{A2Dispatch}/{A2Seal}/{DispatchOwn}/{ActuatorFallback}/{BoardGranted}/{SharedP3}";

        /// <summary>The module: its round reset (ModuleList).</summary>
        internal static Module Register() => new Module("損管舊路徑")
        {
            Reset = Reset,
        };

        /// <summary>Round start: every count back to zero.</summary>
        internal static void Reset()
        {
            RankRaise = A3Force = A56Weight = A2Dispatch = A2Seal = DispatchOwn = ActuatorFallback = BoardGranted = SharedP3 = 0;
            rankAt = a3At = a56At = a2DispatchAt = a2SealAt = sharedAt = -1;
        }
    }
}
