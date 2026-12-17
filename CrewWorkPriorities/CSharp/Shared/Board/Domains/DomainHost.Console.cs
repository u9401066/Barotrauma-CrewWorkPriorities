// contract 2.22.0 (base commit). Owner after fan-out: P1 matrix. Connected by the base: the plugin's "cwp.matrix" hook and the
// Lua command cwp_matrix call Command.
// TODO(P1): the matrix itself (14 rows × 5 stages, a mark and the note per cell, the produced counts, the faulted cells).
namespace CrewWorkPriorities
{
    /// <summary>cwp_matrix (2.22): the ship's capability matrix as the domains answered it this round.</summary>
    internal static partial class DomainHost
    {
        /// <summary>cwp_matrix: the matrix, one line per domain (stub until P1: only the count).</summary>
        internal static string Command() =>
            domains.Count == 0 ? "[CWP 矩陣] 還沒有登記任何領域（2.22.0 骨架）" : $"[CWP 矩陣] {domains.Count} 個領域（矩陣的內容由 2.22.0 P1 填）";
    }
}
