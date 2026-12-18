namespace CrewWorkPriorities
{
    /// <summary>後勤 (stock, storage, supply, 2.22 design §2 row 7): it reads and states what 2.21.3 has, and since 2.22.1 the home stock targets (StockTargets).</summary>
    internal sealed class LogisticsDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "後勤";

        /// <summary>
        /// 準備: medicine (MedicalCrafting) and turret ammo (AmmoStock) have targets; 2.22.1 (&lt;HomeFixes stock craft&gt;): docked at
        /// home, suits, oxygen, welding fuel, extinguishers, spare rods and cells have targets too (StockTargets), filled by moving,
        /// drawing from the station and crafting from the sub's own materials; a supply chain of more than two steps has no planner.
        /// </summary>
        public override Stage Prepare(PrepareContext c) =>
            !Fixes.HomeStock.On
                ? Stage.Partial("只有藥和砲彈有目標量、會去做；鋰到彈藥箱這種好幾步的供應沒人規劃（2.22.2）", 0)
                : !Fixes.HomeCraft.On
                    ? Stage.Partial("停靠在家時潛水衣、氧氣瓶、焊槍燃料、滅火器、備用燃料棒、電池有目標量，收好散落的、從哨站拿多的；<HomeFixes craft> 關：不會自己做", StockTargets.Rows.Count)
                    : Stage.Partial("停靠在家時潛水衣、氧氣瓶、焊槍燃料、滅火器、備用燃料棒、電池有目標量：收好散落的、從哨站拿多的、再用加工台做（材料只用船上的，不吃救命目標要的）；好幾步的供應鏈（鋰到彈藥箱）還沒人規劃（2.22.2）", StockTargets.Rows.Count);

        /// <summary>
        /// 察覺: only the reactor fuel and the machines' slots have a time left; the rest is a count against a fixed minimum
        /// (Readiness). 2.22.7 (C0, SPEC-2.22.7 §6): the stock ledger counts here (StockLedger.Count, K1; nothing until K1 merges,
        /// when the stage's words become "每種庫存都有目標、用量、補救").
        /// </summary>
        public override Stage Detect(DetectContext c)
        {
            StockLedger.Count(c);
            return Stage.Partial("只有反應爐燃料和機器的槽算剩餘時間；其他都是數量對固定最低值", 0);
        }

        /// <summary>
        /// 應對: ammo runs, lending, tank and cell swaps (TurretAmmo, Lending, Recharge); 2.22.1: the stock targets' move, draw and
        /// craft jobs and the decon bin's runs on the work board (StockTargets). 2.22.7 (C0): the ledger raises its gaps as needs
        /// here (StockLedger.Respond, K1; nothing until K1 merges).
        /// </summary>
        public override Stage Respond(RespondContext c)
        {
            StockLedger.Respond(c);
            return Stage.Ran(StockTargets.LiveJobs);
        }

        /// <summary>善後: storage doesn't know its room: "nowhere to put it" is a console line and a retry minutes later (Storage, FloorSweep).</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("收納不知道還有多少空間：沒有地方收就印一行，幾分鐘後再試", 0);

        /// <summary>回報: the checklist says what is short (Readiness), not how much to buy or when it runs out.</summary>
        public override Stage Report(ReportContext c) =>
            !Readiness.Settings.Enabled
                ? Stage.Off("<Readiness enabled> 關：港口不報缺什麼")
                : Stage.Partial("整備清單說缺什麼，不說要買多少、什麼時候會用完", 0);
    }
}
