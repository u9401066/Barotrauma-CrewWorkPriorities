// contract 2.22.4 C0 (SPEC-2.22.4 §3.5, §4.3). Owner after fan-out: K2. 2.22.4 K2: every lease state write goes through
// SetState (the grant's first write, the sweep's arrival, ParkNow, ResumeNow; lint R30 counts any write left elsewhere). Under
// <MachineFixes leasemachine> each lease granted while it is on has a silent run of LeaseMirror.Spec keyed by the lease's id
// (begun at the grant, ended when the lease leaves the tables); a write the table allows steps it, any other write is still
// applied (stability over purity) and reported once per (from, to) per round: "[CWP 租約] 不合法的轉移：A → B（why）".
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The lease mirror (L2, 2.22.4 §3.5): every lease state write goes through <see cref="SetState"/>.</summary>
    internal static partial class Leases
    {
        /// <summary>The mirror's runs (built on first use; silent: the lease journal already says every write).</summary>
        private static Tracked<LeasePhase, LeaseMove> mirror;
        /// <summary>The (from, to) pairs already reported illegal this round (from × 8 + to).</summary>
        private static readonly HashSet<int> illegalSaid = new HashSet<int>();
        /// <summary>The lease a mirror step is checking (the invariant reads its holder and site).</summary>
        private static BoardLease checking;

        /// <summary>The mirror (the live check and the round line read it).</summary>
        internal static Tracked<LeasePhase, LeaseMove> Mirror => mirror ??= new Tracked<LeasePhase, LeaseMove>(LeaseMirror.Spec(), "租約")
        {
            Silent = true,
            Alarms = false,
            Check = MirrorInvariant,
        };

        /// <summary>Lease state writes this round the mirror's table doesn't allow (applied anyway).</summary>
        public static int IllegalWrites { get; private set; }

        /// <summary>
        /// Writes a lease's state, for <paramref name="why"/>. The write is always applied; with &lt;MachineFixes leasemachine&gt;
        /// on and the lease mirrored, a move the table allows steps the mirror and any other is counted, reported once per
        /// pair per round and forced into the mirror. Off: the lease stops being mirrored (writes made while off aren't seen).
        /// </summary>
        internal static void SetState(BoardLease lease, LeaseState to, string why)
        {
            if (lease == null) { return; }
            lease.State = to;
            if (mirror == null || lease.Id <= 0 || !mirror.TryGet(lease.Id, out var run)) { return; }
            if (!Fixes.MachineLease.On)
            {
                mirror.End(lease.Id);
                return;
            }
            var phase = LeaseMirror.Of(to);
            if (LeaseMirror.Move(run.State, phase) is not LeaseMove move) { return; }
            double now = Timing.TotalTime;
            if (mirror.Spec.TryNext(run.State, move, out _))
            {
                checking = lease;
                try { mirror.Step(lease.Id, move, now, why); }
                finally { checking = null; }
                return;
            }
            IllegalWrites++;
            if (illegalSaid.Add((int)run.State * 8 + (int)phase))
            {
                Log.Problem(LogArea.Board, $"[CWP 租約] 不合法的轉移：{mirror.Spec.Words(run.State)} → {mirror.Spec.Words(phase)}（{lease.Label}，{why}）");
            }
            mirror.Set(lease.Id, phase, now, lease.Bot?.Name, why);
        }

        /// <summary>The grant's mirror: a run in Travelling for the new lease (its id is set), when &lt;MachineFixes leasemachine&gt; is on.</summary>
        private static void MirrorBegin(BoardLease lease, double now)
        {
            if (!Fixes.MachineLease.On || lease == null || lease.Id <= 0) { return; }
            Mirror.Begin(lease.Id, lease.Bot?.Name, now);
            if (lease.State != LeaseState.Travelling) { mirror.Set(lease.Id, LeaseMirror.Of(lease.State), now, lease.Bot?.Name, "授予"); }
        }

        /// <summary>The lease left the tables (ended, handed over, forgotten): its run ends, nothing is said.</summary>
        private static void MirrorEnd(BoardLease lease)
        {
            if (mirror != null && lease != null && lease.Id > 0) { mirror.End(lease.Id); }
        }

        /// <summary>The mirror's phase is the lease's state's (true when the lease isn't mirrored; <paramref name="mirrored"/> says which).</summary>
        internal static bool MirrorAgrees(BoardLease lease, out bool mirrored)
        {
            mirrored = false;
            if (mirror == null || lease == null || lease.Id <= 0 || !mirror.TryGet(lease.Id, out var run)) { return true; }
            mirrored = true;
            return run.State == LeaseMirror.Of(lease.State);
        }

        /// <summary>The invariant at a mirror step (§3.8): → Working with a site room needs the holder in that room.</summary>
        private static string MirrorInvariant(int key, LeasePhase from, LeasePhase to)
        {
            var lease = checking;
            if (to != LeasePhase.Working || lease == null || lease.Offer.SiteHull <= 0) { return null; }
            var hull = lease.Bot?.CurrentHull;
            return hull != null && hull.ID == lease.Offer.SiteHull ? null : $"{lease.Label}：→ 照做，但 {lease.Bot?.Name ?? "?"} 不在工作的房間";
        }

        /// <summary>Round start: the round's reports start over (the runs end with their leases, and MachineWatch forgets them).</summary>
        internal static void MirrorReset()
        {
            illegalSaid.Clear();
            IllegalWrites = 0;
            checking = null;
        }
    }
}
