namespace CrewWorkPriorities
{
    /// <summary>後勤 (stock, storage, supply, 2.22 design §2 row 7), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class LogisticsDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "後勤";

        /// <summary>準備: only medicine (MedicalCrafting) and turret ammo (AmmoStock) have a target and are made; a supply chain of several steps has no planner.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("只有藥和砲彈有目標量、會去做；鋰到彈藥箱這種好幾步的供應沒人規劃（2.22.2）", 0);

        /// <summary>察覺: only the reactor fuel and the machines' slots have a time left; the rest is a count against a fixed minimum (Readiness).</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("只有反應爐燃料和機器的槽算剩餘時間；其他都是數量對固定最低值", 0);

        /// <summary>應對: ammo runs, lending, tank and cell swaps (TurretAmmo, Lending, Recharge).</summary>
        public override Stage Respond(RespondContext c) => Stage.Ran(0);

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
