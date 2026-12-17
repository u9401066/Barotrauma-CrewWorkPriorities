// contract 2.22.1 (base commit). Owner after fan-out: P4 station (fills the station's spares, the surplus, the tidying, the
// cleanup filter, the departure hand-off and the docked summary; the public members are frozen).
namespace CrewWorkPriorities
{
    /// <summary>
    /// 哨站管理 (2.22.1, SPEC §7, §8): our own station kept ready while docked: its machines' spares by machine count and
    /// this stay's use (C9), the sub's surplus moved in (D6), its storage homes tidy, vanilla's cleanup kept from spinning
    /// on what CWP refuses, the station jobs ended on the departure recall, and the docked summary line.
    /// </summary>
    internal static partial class Harbor
    {
        /// <summary>The module: its step and round reset (switches and numbers in &lt;HomeFixes&gt;).</summary>
        internal static Module Register() => new Module("哨站管理")
        {
            Reset = Reset,
        };

        /// <summary>
        /// The docked summary (SPEC §8.1): "[CWP 母港] 停靠 12 分｜值班 Brady｜做完：…｜還缺：…｜要玩家決定：…". Contract
        /// stub: "" (nothing printed).
        /// </summary>
        public static string Summary() => "";

        /// <summary>Station jobs left (spares, surplus, tidy, return) for the backlog. Contract stub: 0.</summary>
        public static int Open => 0;

        /// <summary>Round start: forgets this stay's use and the summary's state.</summary>
        private static void Reset() { }
    }
}
