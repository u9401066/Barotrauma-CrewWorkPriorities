using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 母港 (our own Home &amp; Harbor station, 2.22 design §2 row 10; 2.22.1 母港自主, SPEC §12). 報告 is Off when the docked
    /// summary is off; away from the station Partial, with what is not covered then; docked Ran only when every feature switch
    /// behind the stage is on, else Partial naming the switches that may be off (2.22.9: the retired restore switches are gone). 應對 is never more than Partial: the
    /// station's own guns are its people's, and its research and the residents' workstations are not touched (2.23.0: an attack on the
    /// station has its plan, StationDefence).
    /// </summary>
    internal sealed class HomeDomain : ShipDomain
    {
        /// <summary>The note of 應對 while docked: what home autonomy doesn't cover at all.</summary>
        private const string RespondGap = "哨站自己的砲由居民操作；哨站的研究和居民的工作站不碰";

        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "母港";

        /// <summary>Docked at our station (the stages that need it).</summary>
        private static bool Docked => HomeScope.Joined && HomeScope.Station != null;

        /// <summary>Every one of the switches given is on.</summary>
        private static bool AllOn(params Fixes.Switch[] switches) => switches.All(s => s.On);

        /// <summary>
        /// 準備: docked, the station's spares are kept to 2 per machine + the reserve + this stay's use (Harbor, stationstock),
        /// the sub's stock targets (stock, craft) and the departure top-up; away, an unloaded station isn't simulated.
        /// </summary>
        public override Stage Prepare(PrepareContext c) =>
            !Docked ? Stage.Partial("離家時哨站不模擬，存量不依離家多久估；停靠時才把哨站備品補到每台機器 2 個 + 保留量 + 這次用量", 0)
            : !AllOn(Fixes.HomeStock, Fixes.HomeCraft)
                ? Stage.Partial("<HomeFixes stock craft> 有關掉的：船上的庫存目標或自動製作那部分沒做", Harbor.SpareLines.Count)
            : Stage.Ran(Harbor.SpareLines.Count);

        /// <summary>
        /// 察覺: docked, the stock gaps, the station's spares against their targets and the players' requests (chat, the
        /// fabricator seen) are read each scan (nothing is written to the ledger here: 0); away, nothing is known of the station.
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            !Docked ? Stage.Partial("只有連著自家哨站或站裡有人時才知道哨站的狀況；離家期間什麼都不知道", 0)
            : !AllOn(Fixes.HomeStock, Fixes.Requests)
                ? Stage.Partial("<HomeFixes stock requests> 有關掉的：缺什麼或玩家要什麼有一部分不看", 0)
            : Stage.Ran(0);

        /// <summary>
        /// 應對: docked, the home work (spares, surplus, tidying, the players' requests, stock, the sub watch) is offered on
        /// the work board and ranked by value (counts the station-side home jobs). Always Partial (<see cref="RespondGap"/>).
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            !Docked ? Stage.Partial("家裡的工作只在停靠自家哨站時上工作板；沒接上的哨站只有留在裡面的人自己應戰；哨站的研究和居民的工作站不碰", 0)
            : !AllOn(Fixes.Requests, Fixes.FabHelp, Fixes.HomeCraft, Fixes.DeconBin, Fixes.HomeStationDefence)
                ? Stage.Partial("哨站的研究和居民的工作站不碰；<HomeFixes requests fabhelp craft deconbin stationdefence> 有關掉的，那部分沒做",
                    HomeJobs.All.Count(j => j.Place == HomePlace.Station))
            : Stage.Partial(RespondGap, HomeJobs.All.Count(j => j.Place == HomePlace.Station));

        /// <summary>
        /// 善後: docked, the overhaul, the station's spares, the surplus to the station, the station's tidying, the crew's
        /// rest and the docked summary; on the departure recall the station's things are put down in the station.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            !Fixes.DockSummary.On ? Stage.Off("<HomeFixes summary> 關：沒有停靠摘要（整修、補貨照常）")
            : !Docked ? Stage.Partial("停靠時才整修、補哨站備品、把多的搬去哨站、收納、休息；離港時哨站的東西放回哨站", 0)
            : !Fixes.HomeRest.On
                ? Stage.Partial("<HomeFixes rest> 關：停靠時的休息那部分沒做", Harbor.Open)
            : Stage.Ran(Harbor.Open);

        /// <summary>回報: docked, the docked summary (console, cwp_home, "!狀態", one radio sentence per stay); away, a player hears the other place's serious trouble (SubAlert).</summary>
        public override Stage Report(ReportContext c) =>
            !Fixes.DockSummary.On ? Stage.Off("<HomeFixes summary> 關：沒有停靠摘要；玩家只會聽到另一邊的嚴重狀況")
            : !Docked ? Stage.Partial("不在家時沒有停靠摘要；在船上、站裡或船外的玩家會聽到另一邊的嚴重狀況", 0)
            : !Fixes.Requests.On ? Stage.Partial("<HomeFixes requests> 關：玩家不能用 !狀態 問，只有主控台和無線電的摘要", 1)
            : Stage.Ran(1);
    }
}
