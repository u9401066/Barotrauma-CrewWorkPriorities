// contract 2.22.4 C0 (SPEC-2.22.4 §4.3, §10.2; the spec's Dispatch.Meter.cs, renamed because a Dispatch.*.cs file must
// declare Dispatch). Owner after fan-out: K4 (the increments at each P1/P2 decision point, the round line, the RESULT field).
// Registered in Outcomes.Register and appended to the [CWP RESULT] line (C0, integrator).
namespace CrewWorkPriorities
{
    /// <summary>
    /// The old damage paths' meter (2.22.4 §10.2): how often each 2.17.1-2.20 path (P1, P2) still decided something this
    /// round, next to the board's own grants, so the next deletion (D2) is decided from numbers.
    /// </summary>
    internal static class OldPathMeter
    {
        /// <summary>A Rank raise was taken (P1).</summary>
        public static int RankRaise;
        /// <summary>An A3 forced repair (P1).</summary>
        public static int A3Force;
        /// <summary>An A5/A6 weight was applied (P1).</summary>
        public static int A56Weight;
        /// <summary>The A2 Dispatch half picked a bot (P2).</summary>
        public static int A2Dispatch;
        /// <summary>The A2 SealGuard half kept a door (P2, a safety, still in use).</summary>
        public static int A2Seal;
        /// <summary>Dispatch picked a bot on its own (no board grant).</summary>
        public static int DispatchOwn;
        /// <summary>The actuator fell back to the old path.</summary>
        public static int ActuatorFallback;
        /// <summary>The board granted damage work (the reference count).</summary>
        public static int BoardGranted;

        /// <summary>
        /// "損管舊路徑：Rank 抬升 a、A3 強修 b、A5/A6 權重 c、A2 派工 d（A2 封洞安全 e，仍在用）、Dispatch 自己派 f、執行器退回 g｜工作板授予 h"
        /// ("": none). C0: "".
        /// </summary>
        public static string RoundLine() => "";

        /// <summary>The ASCII field of the [CWP RESULT] line (" oldpath=…"). C0: "".</summary>
        public static string ResultFields() => "";

        /// <summary>The module: its round reset (ModuleList).</summary>
        internal static Module Register() => new Module("損管舊路徑")
        {
            Reset = Reset,
        };

        /// <summary>Round start: every count back to zero.</summary>
        internal static void Reset()
        {
            RankRaise = A3Force = A56Weight = A2Dispatch = A2Seal = DispatchOwn = ActuatorFallback = BoardGranted = 0;
        }
    }
}
