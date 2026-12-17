using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 母港 (our own Home &amp; Harbor station, 2.22 design §2 row 10; 2.22.1 母港自主, SPEC §12). Each stage is the home
    /// port's switch on and the sub docked at our station: Ran; its switch off: Off (2.22.0); away from the station: Partial,
    /// with what is not covered then.
    /// </summary>
    internal sealed class HomeDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "母港";

        /// <summary>Docked at our station (the stages that need it).</summary>
        private static bool Docked => HomeScope.Joined && HomeScope.Station != null;

        /// <summary>
        /// 準備: docked, the station's spares are kept to 2 per machine + the reserve + this stay's use (Harbor, stationstock)
        /// and the readiness list says what home can't fill; away, an unloaded station isn't simulated.
        /// </summary>
        public override Stage Prepare(PrepareContext c) =>
            !Fixes.StationStock.On ? Stage.Off("<HomeFixes stationstock> 關：哨站備品照 2.22.0（低於保留量才從船上一次搬一個）")
            : !Docked ? Stage.Partial("離家時哨站不模擬，存量不依離家多久估；停靠時才把哨站備品補到每台機器 2 個 + 保留量 + 這次用量", 0)
            : Stage.Ran(Harbor.SpareLines.Count);

        /// <summary>
        /// 察覺: docked, the stock gaps, the station's spares against their targets and the players' requests are read each
        /// scan (nothing is written to the ledger here: 0); away, nothing is known of the station.
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            !Docked ? Stage.Partial("只有連著自家哨站或站裡有人時才知道哨站的狀況；離家期間什麼都不知道", 0) : Stage.Ran(0);

        /// <summary>
        /// 應對: docked, the home work (spares, surplus, tidying, the players' requests, stock) is offered on the work board
        /// and ranked by value (counts the station-side home jobs); an attack on the station has no plan of its own.
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            !Fixes.DockedLoop.On ? Stage.Off("<HomeFixes loop> 關：家裡的工作照 2.22.0，各功能自己挑人")
            : !Docked ? Stage.Partial("家裡的工作只在停靠自家哨站時上工作板；哨站被攻擊時沒有專門的對策；哨站的研究和居民的工作站不碰", 0)
            : Stage.Ran(HomeJobs.All.Count(j => j.Place == HomePlace.Station));

        /// <summary>
        /// 善後: docked, the overhaul, the station's spares, the surplus to the station, the station's tidying, the crew's
        /// rest and the docked summary; on the departure recall the station's things are put down in the station.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            !Fixes.DockSummary.On ? Stage.Off("<HomeFixes summary> 關：沒有停靠摘要（整修、補貨照常）")
            : !Docked ? Stage.Partial("停靠時才整修、補哨站備品、把多的搬去哨站、收納、休息；離港時哨站的東西放回哨站", 0)
            : Stage.Ran(Harbor.Open);

        /// <summary>回報: docked, the docked summary (console, cwp_home, "!狀態", one radio sentence per stay); away, a player hears the other place's serious trouble (SubAlert).</summary>
        public override Stage Report(ReportContext c) =>
            !Fixes.DockSummary.On ? Stage.Off("<HomeFixes summary> 關：沒有停靠摘要；玩家只會聽到另一邊的嚴重狀況")
            : !Docked ? Stage.Partial("不在家時沒有停靠摘要；在船上、站裡或船外的玩家會聽到另一邊的嚴重狀況", 0)
            : Stage.Ran(1);
    }
}
