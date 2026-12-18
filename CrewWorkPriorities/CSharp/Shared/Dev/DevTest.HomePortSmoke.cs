// 2.22.1 P1 home loop: the live check's group "母港" (LiveCheck runs it). Smoke and edge checks on this round's real state,
// read-only, only failures print; no logic mirrored from the code under test.
using Barotrauma;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The live check's group "母港" (2.22.1 母港自主, P1 home loop).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// The group "母港": the loop's mode against the home scope, the three kinds board-solved, the backlog sources
        /// answering, the watch aboard, the rest said once per empty period; each 2.22.1 P1 switch one line (loop, watch, rest).
        /// </summary>
        private static void HomePortSmoke()
        {
            double now = Timing.TotalTime;
            HomeModeCheck(now);
            HomeKindsCheck();
            HomeBacklogCheck();
            HomeWatchAboardCheck(now);
            HomeRestOnceCheck();
            HomeLoopSwitchCheck();
            HomeWatchSwitchCheck();
            HomeRestSwitchCheck();
            // 2.22.8 K6 (ARCHITECTURE 2.22.8 keep watch, information only; the dev harness prints it, a live check prints only failures).
            if (!liveRun) { Log($"母港：留船值班接回 {SubWatch.Rebinds} 次、哨站受傷說明 {Surgery.StationReasons} 次、海圖裡港口通道（ID 被釋放）的房間 {HullChart.FreedRooms} 間"); }
        }

        /// <summary>The mode is Away exactly when our station isn't joined as home (a mode that changed within 2 s, or a step older than 3 s, isn't judged).</summary>
        private static void HomeModeCheck(double now)
        {
            if (!Fixes.DockedLoop.On || now - HomeLoop.SteppedAt > 3.0 || now - HomeLoop.ModeAt < 2.0) { return; }
            bool home = HomeScope.Station != null && HomeScope.IsHome(HomeScope.Station);
            Check("母港：模式和家園範圍一致（不在家 ⇔ 沒接著自家哨站）", (HomeLoop.Mode == HomeMode.Away) == !home,
                $"模式 {HomeModes.Words(HomeLoop.Mode)}，哨站{(HomeScope.Station == null ? "沒有" : home ? "接著" : "沒接著")}");
        }

        /// <summary>Keep, Deliver and Restock are board-solved while their switch is on (the spec in force is the home loop's).</summary>
        private static void HomeKindsCheck()
        {
            var wrong = new[] { WorkKind.Keep, WorkKind.Deliver, WorkKind.Restock }
                .Where(k => (k == WorkKind.Keep ? Fixes.HomeWatch.On : Fixes.DockedLoop.On) && Executor.Spec(k).Solver != KindSolver.Board)
                .Select(WorkKinds.Label).ToList();
            Check("母港：值班、送給玩家、母港工作由工作板分派", wrong.Count == 0, wrong.Count == 0 ? "" : $"不是工作板分派：{string.Join("、", wrong)}");
        }

        /// <summary>Every backlog source answers without throwing, and the home jobs' source is registered.</summary>
        private static void HomeBacklogCheck()
        {
            var counts = HomeBacklog.Counts();
            bool registered = counts.Any(c => c.Name == "家裡的工作");
            var faults = HomeBacklog.Faults.ToList();
            Check("母港：待辦的每個來源都答得出來", registered && faults.Count == 0,
                !registered ? "家裡的工作沒有登記" : faults.Count > 0 ? $"出錯：{string.Join("、", faults)}" : $"{HomeBacklog.Sources} 個來源：{HomeBacklog.Words()}");
        }

        /// <summary>Docked with a watch wanted (two or more fit bots), someone holds it aboard, or I10's 30 s haven't run out.</summary>
        private static void HomeWatchAboardCheck(double now)
        {
            if (!SubWatch.Wanted) { return; }
            double missing = SubWatch.MissingSince;
            Check("母港：停靠時有人在船上值班（或還在 30 秒內）", double.IsNaN(missing) || now - missing < 30.0,
                $"{now - missing:0} 秒沒人在船上值班（{SubWatch.Watcher?.Name ?? "沒有人拿值班"}）");
        }

        /// <summary>The rest line was said at most once in this rest period, and never twice within 10 minutes.</summary>
        private static void HomeRestOnceCheck()
        {
            if (HomeLoop.RestPeriods == 0) { return; }
            Check("母港：休息那句每次只說一次，10 分鐘內不重複", HomeLoop.LinesThisPeriod <= 1 && HomeLoop.ShortestLineGap >= 600.0,
                $"這次說了 {HomeLoop.LinesThisPeriod} 次，最短間隔 {(double.IsPositiveInfinity(HomeLoop.ShortestLineGap) ? "-" : $"{HomeLoop.ShortestLineGap:0} 秒")}");
        }

        /// <summary>
        /// loop: on, every home lease belongs to a live home job and every job is on the feed while the board runs; off,
        /// no home job and no Deliver or Restock lease, the mode Away (2.22.0).
        /// </summary>
        private static void HomeLoopSwitchCheck()
        {
            var homeLeases = Leases.Table.Where(l => l.Kind == WorkKind.Deliver || l.Kind == WorkKind.Restock).ToList();
            if (!Fixes.DockedLoop.On)
            {
                Check("母港 loop 關：沒有家裡的工作，模式是不在家", HomeJobs.All.Count == 0 && homeLeases.Count == 0 && HomeLoop.Mode == HomeMode.Away,
                    $"工作 {HomeJobs.All.Count}、租約 {homeLeases.Count}、模式 {HomeModes.Words(HomeLoop.Mode)}");
                return;
            }
            var orphans = homeLeases.Where(l => HomeJobs.Of(l.Key) == null).Select(l => $"{l.Label}（{l.Bot?.Name}）").ToList();
            var unfed = WorkBoard.Active ? HomeJobs.All.Where(j => !WorkFeed.TryGet(j.Offer.Key, out var e) || !(e.State is FeedState.Open or FeedState.Leased or FeedState.Blocked))
                .Select(j => j.Offer.Label).ToList() : new System.Collections.Generic.List<string>();
            Check("母港 loop：每個家裡的租約都有它的工作，每件工作都在工作板上", orphans.Count == 0 && unfed.Count == 0,
                orphans.Count > 0 ? $"沒有工作的租約：{string.Join("、", orphans.Take(3))}" : unfed.Count > 0 ? $"不在工作板上：{string.Join("、", unfed.Take(3))}" : $"{HomeJobs.All.Count} 件");
        }

        /// <summary>watch: on, at most one Keep lease and its tether aboard the main sub; off, no Keep lease and nothing held (2.22.0's subwatch).</summary>
        private static void HomeWatchSwitchCheck()
        {
            var keeps = Leases.Table.Where(l => l.Kind == WorkKind.Keep).ToList();
            if (!Fixes.HomeWatch.On)
            {
                Check("母港 watch 關：沒有值班租約，哨站照 <Home subwatch>", keeps.Count == 0 && !SubWatch.Held, $"值班租約 {keeps.Count}");
                return;
            }
            bool aboard = keeps.All(l => l.TetherHull != null && l.TetherHull.Submarine == Submarine.MainSub);
            Check("母港 watch：最多一個值班，綁在船上", keeps.Count <= 1 && aboard,
                $"值班租約 {keeps.Count}：{string.Join("、", keeps.Select(l => $"{l.Bot?.Name}@{(l.TetherHull == null ? "?" : HullChart.RoomName(l.TetherHull))}"))}");
        }

        /// <summary>rest: on and resting, each free bot's rest room is aboard the main sub and a room idle may stay in; off, no rest and no rest room.</summary>
        private static void HomeRestSwitchCheck()
        {
            if (!Fixes.HomeRest.On)
            {
                bool none = !HomeLoop.Resting && Roster.Bots.All(b => HomeLoop.RestHull(b) == null);
                Check("母港 rest 關：不休息，idle 照 Profile", none, HomeLoop.Resting ? "還在休息" : "還有休息的房間");
                return;
            }
            if (!HomeLoop.Resting) { return; }
            var bad = Roster.Bots.Select(b => (Bot: b, Room: HomeLoop.RestHull(b)))
                .Where(x => x.Room != null && (x.Room.Submarine != Submarine.MainSub || x.Room.AvoidStaying)).Select(x => $"{x.Bot.Name}@{HullChart.RoomName(x.Room)}").ToList();
            Check("母港 rest：休息的房間都在船上、待得住", bad.Count == 0, string.Join("、", bad.Take(3)));
        }
    }
}
