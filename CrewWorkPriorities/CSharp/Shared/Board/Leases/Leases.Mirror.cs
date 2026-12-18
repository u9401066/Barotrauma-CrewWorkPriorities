// contract 2.22.4 C0 (SPEC-2.22.4 §3.5, §4.3). Owner after fan-out: K2 (the validation against LeaseMirror.Spec under
// <MachineFixes leasemachine>, the problem line "[CWP 租約] 不合法的轉移" once per (from, to) per round and its count, and the
// four writes in Leases.Grant.cs, Leases.Sweep.cs and Leases.cs moved here; lint R30 counts the writes left elsewhere).
namespace CrewWorkPriorities
{
    /// <summary>The lease mirror (L2, 2.22.4 §3.5): every lease state write goes through <see cref="SetState"/>.</summary>
    internal static partial class Leases
    {
        /// <summary>
        /// Writes a lease's state, for <paramref name="why"/>. C0: the plain write (2.22.3 behaviour; K2 validates it against
        /// the mirror's table and still applies an illegal one: stability over purity).
        /// </summary>
        internal static void SetState(BoardLease lease, LeaseState to, string why)
        {
            if (lease == null) { return; }
            lease.State = to;
        }
    }
}
