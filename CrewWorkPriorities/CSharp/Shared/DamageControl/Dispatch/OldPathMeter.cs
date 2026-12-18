// 2.22.4 (K4, SPEC-2.22.4 §4.3, §10.2; the spec's Dispatch.Meter.cs, renamed because a Dispatch.*.cs file must declare
// Dispatch). The increments sit at each P1/P2 decision point (Dispatch.Rank, RepairRules A2/A3/A5-A6, Dispatch.Apply,
// Dispatch.Actuate); registered in ModuleList, its round line in Outcomes.Register, its field on the [CWP RESULT] line.
// The decision points in vanilla's priority patches run per bot per objective several times a second, so those five count
// seconds in which the path decided something (one per second at most: a unit, not an estimate); the other three count events.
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
        /// <summary>Seconds in which the A2 Dispatch half kept a seal job's welder sealing (P2).</summary>
        public static int A2Dispatch;
        /// <summary>Seconds in which the A2 SealGuard half kept an allotted welder sealing (a safety, still in use).</summary>
        public static int A2Seal;
        /// <summary>Jobs Dispatch gave on its own (no board grant: damageboard off).</summary>
        public static int DispatchOwn;
        /// <summary>Duty leases the actuator gave back to the old path (no objective of its own to run).</summary>
        public static int ActuatorFallback;
        /// <summary>Duty leases granted from the board's own offers and actuated (the reference count).</summary>
        public static int BoardGranted;

        /// <summary>The whole second each per-second counter last counted (-1: not yet this round).</summary>
        private static long rankAt = -1, a3At = -1, a56At = -1, a2DispatchAt = -1, a2SealAt = -1;

        /// <summary>A Rank raise was taken (P1; counted once per second).</summary>
        internal static void NoteRank() => PerSecond(ref rankAt, ref RankRaise);

        /// <summary>A3 forced a repair (P1; counted once per second).</summary>
        internal static void NoteA3() => PerSecond(ref a3At, ref A3Force);

        /// <summary>An A5/A6 weight was applied (P1; counted once per second).</summary>
        internal static void NoteA56() => PerSecond(ref a56At, ref A56Weight);

        /// <summary>The A2 Dispatch half kept a welder sealing (P2; counted once per second).</summary>
        internal static void NoteA2Dispatch() => PerSecond(ref a2DispatchAt, ref A2Dispatch);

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
        /// "損管舊路徑：Rank 抬升 a 秒、A3 強修 b 秒、A5/A6 權重 c 秒、A2 派工 d 秒（A2 封洞安全 e 秒，仍在用）、Dispatch 自己派 f 次、
        /// 執行器退回 g 次｜工作板授予 h 次", written every round where the bots are simulated, zeros included (the zeros are the
        /// D2 evidence); "" elsewhere.
        /// </summary>
        public static string RoundLine() =>
            !Config.IsAuthority ? "" :
            $"損管舊路徑：Rank 抬升 {RankRaise} 秒、A3 強修 {A3Force} 秒、A5/A6 權重 {A56Weight} 秒、A2 派工 {A2Dispatch} 秒（A2 封洞安全 {A2Seal} 秒，仍在用）、" +
            $"Dispatch 自己派 {DispatchOwn} 次、執行器退回 {ActuatorFallback} 次｜工作板授予 {BoardGranted} 次";

        /// <summary>The ASCII field of the [CWP RESULT] line: " oldpath=rank/a3/a56/a2d/a2s/own/fallback/granted".</summary>
        public static string ResultFields() =>
            $" oldpath={RankRaise}/{A3Force}/{A56Weight}/{A2Dispatch}/{A2Seal}/{DispatchOwn}/{ActuatorFallback}/{BoardGranted}";

        /// <summary>The module: its round reset (ModuleList).</summary>
        internal static Module Register() => new Module("損管舊路徑")
        {
            Reset = Reset,
        };

        /// <summary>Round start: every count back to zero.</summary>
        internal static void Reset()
        {
            RankRaise = A3Force = A56Weight = A2Dispatch = A2Seal = DispatchOwn = ActuatorFallback = BoardGranted = 0;
            rankAt = a3At = a56At = a2DispatchAt = a2SealAt = -1;
        }
    }
}
