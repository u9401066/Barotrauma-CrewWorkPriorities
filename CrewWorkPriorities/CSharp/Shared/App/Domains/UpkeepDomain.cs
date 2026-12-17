namespace CrewWorkPriorities
{
    /// <summary>保養 (2.22 design §2 row 8): the 2.22.0 adapter, with 2.22.1's station spares by use in its Recover.</summary>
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

        /// <summary>
        /// 善後: docked, the overhaul to 100 % (a device a station dweller repairs is left to them) and, with
        /// &lt;HomeFixes stationstock&gt;, the station's spares by its machines and this stay's use; still nobody tops up
        /// welding fuel, foam or tanks to a target after a crisis at sea (the empties only take spent ones back).
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            !Fixes.StationStock.On
                ? Stage.Partial("停靠時整修；哨站備品照 2.22.0 的保留量；危機之後沒人把焊料、泡沫、氧氣瓶補回目標量（2.22.3）", 0)
                : Stage.Partial("停靠時整修（居民在修的不搶）、哨站備品照機器數和這次用量補；在海上危機之後沒人把焊料、泡沫、氧氣瓶補回目標量（2.22.3）", Upkeep.OverhaulLeft);

        /// <summary>回報: the upkeep round's findings are one console line (Upkeep.Round); docked at home the summary counts the repairs.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("巡檢結果只印一行主控台；停靠摘要算修了幾個，但不告訴玩家哪些裝置快壞了", 0);
    }
}
