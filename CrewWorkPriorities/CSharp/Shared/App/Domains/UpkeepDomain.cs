namespace CrewWorkPriorities
{
    /// <summary>保養 (2.22 design §2 row 8), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class UpkeepDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "保養";

        /// <summary>準備: the overhaul while docked at a friendly outpost or home (Upkeep.DockedSafe, &lt;Upkeep overhaul&gt;); upgrades and capacity are not seen.</summary>
        public override Stage Prepare(PrepareContext c) =>
            !Upkeep.Settings.Enabled
                ? Stage.Off("<Upkeep enabled> 關：停靠時不整修、不巡檢")
                : Stage.Partial("停靠友方前哨站或自家哨站時把裝置整修到設定值；看不到升級和容量，不會建議工具或升級", 0);

        /// <summary>察覺: devices are known by looking (Awareness), the upkeep round walks the rooms (also at sea), WeldWatch watches the welders.</summary>
        public override Stage Detect(DetectContext c) =>
            !Upkeep.Settings.Enabled ? Stage.Partial("<Upkeep enabled> 關：不巡檢，裝置只靠看到和 WeldWatch", 0) : Stage.Ran(0);

        /// <summary>應對: vanilla's repairs ranked by RepairRules (not under &lt;Upkeep&gt;), plus the damage-control dispatch.</summary>
        public override Stage Respond(RespondContext c) => Stage.Ran(0);

        /// <summary>善後: nobody tops up welding fuel, foam or oxygen tanks after a crisis (the empties only take spent ones back).</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("危機之後沒人把焊料、泡沫、氧氣瓶補回目標量（空罐回收只處理用完的）（2.22.3）", 0);

        /// <summary>回報: the upkeep round's findings are one console line (Upkeep.Round); no player hears which devices are wearing out.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("巡檢結果只印一行主控台，不告訴玩家哪些裝置快壞了", 0);
    }
}
