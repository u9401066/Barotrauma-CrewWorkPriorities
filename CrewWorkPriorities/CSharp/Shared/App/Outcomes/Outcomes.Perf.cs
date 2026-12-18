// contract 2.22.4 C0 (SPEC-2.22.4 §10.2, §11). Owner after fan-out: K1. Registered in Outcomes.Register and appended to the
// [CWP RESULT] line (C0, integrator); both return "" until K1 writes them.
namespace CrewWorkPriorities
{
    /// <summary>The round report's frame and phase line, and its RESULT fields (2.22.4 §10.2, §11).</summary>
    internal static partial class Outcomes
    {
        /// <summary>
        /// The round line of the frame driver ("": none): "效能：最慢畫格 X 毫秒、超過 8 毫秒 N 格；工作板 平均 a / 最慢 b 毫秒；
        /// 出航檢查 最慢 c；相位最慢 「P」 d；退回舊路 L；過期 S". C0: "".
        /// </summary>
        internal static string FrameReport() => "";

        /// <summary>
        /// The ASCII fields of the [CWP RESULT] line (" frame_max=… frame_slow=… phase_max=… lazy=… board_avg=… board_max=…
        /// depart_max=…"; each with a leading space). C0: "".
        /// </summary>
        internal static string FrameResultFields() => "";
    }
}
