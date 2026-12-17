// contract 2.22.2 C0 (SPEC-2.22.2.md §2.7 "Labels"). Owner after fan-out: K4 (the table is App/ObjectiveLabels.cs). The
// signatures are frozen: WorkBoard.Apply calls Stamp, the journal (K1) may call Original.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The crew-list labels (SPEC-2.22.2 §2.7): CWP's objectives and actuated work carry a vanilla order's identifier (or a
    /// hidden CWP order's) so the client's crew list shows an icon; no order is given. C0 stubs: nothing is stamped.
    /// </summary>
    internal static class Labels
    {
        /// <summary>Sets the label of every objective of <paramref name="manager"/> that has one in the table. C0 stub: none.</summary>
        public static void Stamp(AIObjectiveManager manager) { }

        /// <summary>The identifier the objective had before it was stamped (its own when it never was).</summary>
        public static Identifier Original(AIObjective objective) => objective?.Identifier ?? Identifier.Empty;
    }
}
