// contract 2.22.4 C0 (SPEC-2.22.4 §10.3; the spec's DevTest.MachineSmoke, renamed: UpkeepSmoke has a MachineSmoke). Owner
// after fan-out: K2. Called by LiveCheck's group "狀態機" (DevTest.LiveCheck.cs, integrator). Smoke and edge checks on this
// round's real state, read-only, only failures print. 2.22.4 K2: the catalog's specs; a crew run per managed bot; each
// mirrored lease's phase against its LeaseState; no overdue run unreported; the monotone rule read again from vanilla
// (IsIncapacitated, IsUnconscious, IsDead) and the order/reflex delegates now; Combat only near a combat signal.
using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "狀態機" (2.22.4, K2).</summary>
    internal static partial class DevTest
    {
        /// <summary>The crew machine's tick counts as recent this long (s): its runs are compared only then.</summary>
        private const double MachineSmokeFresh = 2.5;
        /// <summary>Combat is right while a combat source held within this many seconds (5 s settle, slow ticks, margin).</summary>
        private const double MachineSmokeCombat = 35.0;

        /// <summary>
        /// The group "狀態機" (§10.3): the catalog's specs valid; a crew machine per managed bot; a lease mirror per live lease
        /// in step with it; no overdue run unreported; the monotone rule (a Free bot has no preempting signal, at its tick and
        /// now); Combat only with combat, boarders or an engaged enemy vessel in the last 35 s.
        /// </summary>
        private static void StateMachineSmoke()
        {
            double now = Timing.TotalTime;
            int ok = 0, all = 0;
            var bad = new List<string>();
            foreach (var spec in MachineCatalog.All())
            {
                all++;
                string problem = spec.Validate();
                if (string.IsNullOrEmpty(problem)) { ok++; } else { bad.Add(problem); }
            }
            Check("狀態機：規格都合法", ok == all, $"{ok}/{all}；{string.Join("；", bad)}");
            StateMachineSmokeBots(now);
            StateMachineSmokeLeases();
            // 2.22.5 (integrator, NOTES-K3 §1.6): the escort and reactor-warden mirrors saw no move their tables refuse.
            if (Fixes.MachineMirrors.On) { Check("狀態機：陪同與顧爐鏡像沒有不合法的轉移", Mirrors.Illegal == 0, $"不合法 {Mirrors.Illegal} 次"); }
            int unreported = Outcomes.Unreported();
            Check("狀態機：逾時的都有報", unreported == 0, $"逾時未報 {unreported}");
            if (ShipMode.Live && ShipMode.Mode == ShipModeState.Combat)
            {
                double since = now - ShipSignalSource.EngagedSeenAt;
                Check("船況：戰鬥時真的在交戰", since <= MachineSmokeCombat, $"上次交戰訊號 {since:0} 秒前");
            }
        }

        /// <summary>Every managed bot of a fresh roster has a crew run; a Free bot has no preempting signal at its tick and now.</summary>
        private static void StateMachineSmokeBots(double now)
        {
            if (!Roster.Fresh || BotStates.Ticks == 0) { return; }
            var missing = new List<string>();
            var looser = new List<string>();
            foreach (var bot in Roster.Bots)
            {
                if (bot == null || bot.Removed || bot.IsDead) { continue; }
                if (!BotStates.Has(bot))
                {
                    missing.Add(bot.Name);
                    continue;
                }
                if (!BotStates.LastTick(bot, out var at, out double when) || now - when > MachineSmokeFresh) { continue; }
                if (!BotStates.Machine.TryGet(bot.ID, out var run) || run.State != BotState.Free) { continue; }
                var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
                bool downNow = bot.IsIncapacitated || bot.IsUnconscious;
                bool orderedNow = manager != null && Roster.Ordered(manager);
                bool reflexNow = Roster.InReflex(bot);
                if ((at.Down && downNow) || (at.Ordered && orderedNow) || (at.Reflex && reflexNow))
                {
                    looser.Add($"{bot.Name}（{(downNow ? "倒地" : orderedNow ? "玩家命令" : "反射")}）");
                }
            }
            Check("名冊：每個受管理的 bot 都有狀態機", missing.Count == 0, string.Join("、", missing));
            Check("名冊：有空的人沒有搶先的訊號（不比舊判斷鬆）", looser.Count == 0, string.Join("、", looser));
        }

        /// <summary>Each mirrored live lease's phase is its state's (only with &lt;MachineFixes leasemachine&gt; on and some lease mirrored).</summary>
        private static void StateMachineSmokeLeases()
        {
            if (!Fixes.MachineLease.On) { return; }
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
