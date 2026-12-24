// contract 2.22.4 C0 (SPEC-2.22.4 §10.3; the spec's DevTest.MachineSmoke, renamed: UpkeepSmoke has a MachineSmoke). Owner
// after fan-out: K2. Called by LiveCheck's group "狀態機" (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this
// round's real state, read-only, only failures print. 2.22.4 K2: the catalog's specs; each mirrored lease's phase against
// its LeaseState; no overdue run unreported; Combat only near a combat signal.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "狀態機" (2.22.4, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>Combat is right while a combat source held within this many seconds (5 s settle, slow ticks, margin).</summary>
        private const double MachineSmokeCombat = 35.0;

        /// <summary>
        /// The group "狀態機" (§10.3): the catalog's specs valid; a lease mirror per live lease
        /// in step with it; no overdue run unreported; Combat only with combat, boarders or an engaged enemy vessel in the last 35 s.
        /// </summary>
        private static void StateMachineSmoke()
        {
            double now = GameClock.Now;
            int ok = 0, all = 0;
            var bad = new List<string>();
            foreach (var spec in MachineCatalog.All())
            {
                all++;
                string problem = spec.Validate();
                if (string.IsNullOrEmpty(problem)) { ok++; } else { bad.Add(problem); }
            }
            Check("狀態機：規格都合法", ok == all, $"{ok}/{all}；{string.Join("；", bad)}");
            StateMachineSmokeLeases();
            // 2.22.5 (integrator, NOTES-K3 §1.6): the escort and reactor-warden mirrors saw no move their tables refuse.
            Check("狀態機：陪同與顧爐鏡像沒有不合法的轉移", Mirrors.Illegal == 0, $"不合法 {Mirrors.Illegal} 次");
            int unreported = Outcomes.Unreported();
            Check("狀態機：逾時的都有報", unreported == 0, $"逾時未報 {unreported}");
            if (ShipMode.Live && ShipMode.Mode == ShipModeState.Combat)
            {
                double since = now - ShipSignalSource.EngagedSeenAt;
                Check("船況：戰鬥時真的在交戰", since <= MachineSmokeCombat, $"上次交戰訊號 {since:0} 秒前");
            }
        }

        /// <summary>Each mirrored live lease's phase is its state's (only with &lt;MachineFixes leasemachine&gt; on and some lease mirrored).</summary>
        private static void StateMachineSmokeLeases()
        {
            int mirrored = 0, unmirrored = 0;
            var off = new List<string>();
            foreach (var lease in Leases.All())
            {
                if (lease == null || !lease.Live) { continue; }
                bool agrees = Leases.MirrorAgrees(lease, out bool has);
                if (!has) { unmirrored++; continue; }
                mirrored++;
                if (!agrees) { off.Add($"{lease.Label} {lease.State}"); }
            }
            if (mirrored == 0) { return; }
            Check("租約：鏡像跟租約狀態一致", off.Count == 0, $"鏡像 {mirrored}、沒鏡像 {unmirrored}；{string.Join("、", off)}");
        }
    }
}
