// contract 2.22.4 C0 (SPEC-2.22.4 §10.2, §11). Owner after fan-out: K2. Registered in Outcomes.Register and appended to the
// [CWP RESULT] line (C0, integrator); all return "" until K2 writes them.
namespace CrewWorkPriorities
{
    /// <summary>The round report's ship mode, crew machine and machine-check lines, and their RESULT fields (2.22.4 §10.2).</summary>
    internal static partial class Outcomes
    {
        /// <summary>"船況：航行 t1、警戒 t2、戰鬥 t3、進水 t4、棄船 t5 秒；與舊旗標不一致 n 次" ("": none). C0: "".</summary>
        internal static string ShipModeReport() => "";

        /// <summary>"名冊：狀態機 N 人；等候(dwell) 擋下 b 次；與舊判斷不一致 d 次（比舊的鬆 0）" ("": none). C0: "".</summary>
        internal static string BotStateReport() => "";

        /// <summary>"狀態機：規格 N/N 通過；不變式違反 v；不合法租約轉移 i；逾時未報 0" ("": none). C0: "".</summary>
        internal static string MachineReport() => "";

        /// <summary>The ASCII fields of the [CWP RESULT] line (" l3_looser=…"; with a leading space). C0: "".</summary>
        internal static string MachineResultFields() => "";
    }
}
