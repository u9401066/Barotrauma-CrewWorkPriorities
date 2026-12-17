namespace CrewWorkPriorities
{
    /// <summary>母港 (our own Home &amp; Harbor station, 2.22 design §2 row 10), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class HomeDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "母港";

        /// <summary>準備: before leaving, the station's machines are topped up (Refuel.Leaving) and its spares restocked to a reserve (Upkeep.Restock); not by how long we will be away.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("離家前把哨站的機器補到離家量（預設氧 60%、燃料 50%）、備品補到保留量；不依離家多久估存量", 0);

        /// <summary>察覺: the station is seen only while joined or while crew are in it (HomeScope); away, nothing is known of it.</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("只有連著自家哨站或站裡有人時才知道哨站的狀況；離家期間什麼都不知道", 0);

        /// <summary>應對: a flooding station is called out (DamageControl.Station) and its air and machines kept while crew are in it; an attack on the station has no plan of its own.</summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("哨站進水會喊、站裡有人時照顧空氣和機器；哨站被攻擊時沒有專門的對策", 0);

        /// <summary>善後: docked at home: the overhaul, the upkeep round, the restock (Upkeep); the crew left in the station only come aboard on the departure recall (Departure.Home).</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("停靠時整修、巡檢、補哨站存量；還在站裡的人只靠出航召回（玩家坐上駕駛台才觸發）", 0);

        /// <summary>回報: a player hears the other place's serious trouble (SubAlert, 2.20.6); no summary on docking.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("在船上、站裡或船外的玩家會聽到另一邊的嚴重狀況；沒有停靠摘要", 0);
    }
}
