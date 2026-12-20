// 2.22.10 K1 (SPEC-2.22.10 §3.2 V1, §10.3 不變式 (a)): what the executor knows for the invariant check, read-only. Split from
// Executor.cs (400 lines). No allocation beyond the caller's list.
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The executor's side of invariant V1 (2.22.10 §10.3 不變式 (a)).</summary>
    internal static partial class Executor
    {
        /// <summary>A spec was defined for <paramref name="kind"/> (App/BoardKinds*.cs); false: only the made-up default answers.</summary>
        internal static bool Defined(WorkKind kind) => specs.ContainsKey(kind);

        /// <summary>
        /// V1 (a), the binding half: every live lease that names its objective is bound to it, and every bound objective carries
        /// only live leases. Adds one line per break to <paramref name="into"/> (at most <paramref name="most"/>); returns how
        /// many live leases with an objective it looked at.
        /// </summary>
        internal static int BindingProblems(List<string> into, int most)
        {
            int looked = 0;
            foreach (var lease in Leases.Table)
            {
                if (lease == null || !lease.Live || lease.Objective == null) { continue; }
                looked++;
                if (bound.TryGetValue(lease.Objective, out var leases) && leases.Contains(lease)) { continue; }
                if (into.Count < most) { into.Add($"{lease.Bot?.Name ?? "?"} 的 {WorkKinds.Label(lease.Key.Kind)} 租約：目標沒有綁在租約上"); }
            }
            foreach (var pair in bound)
            {
                foreach (var lease in pair.Value)
                {
                    if (lease != null && lease.Live) { continue; }
                    if (into.Count < most) { into.Add($"{pair.Key.GetType().Name}：綁著已結束的租約（{(lease == null ? "空" : WorkKinds.Label(lease.Key.Kind))}）"); }
                }
            }
            return looked;
        }
    }
}
