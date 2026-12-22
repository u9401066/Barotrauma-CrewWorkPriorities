namespace CrewWorkPriorities
{
    /// <summary>
    /// 後勤 (stock, storage, supply, 2.22 design §2 row 7): it reads and states what 2.21.3 has, since 2.22.1 the home stock
    /// targets (StockTargets), and since 2.22.7 (K1, &lt;StockFixes ledger&gt;) the stock ledger: one target table at sea and in port.
    /// </summary>
    internal sealed class LogisticsDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "後勤";

        /// <summary>
        /// 準備: medicine (MedicalCrafting) and turret ammo (AmmoStock) have targets; 2.22.1 (&lt;HomeFixes stock craft&gt;): docked at
        /// home, suits, oxygen, welding fuel, extinguishers, spare rods and cells have targets too (StockTargets). 2.22.7 (K1): with
        /// the ledger on, every stock has a target, a reorder point and its remedies at sea and in port (one table); a supply chain
        /// of more than two steps still has no planner.
        /// </summary>
        public override Stage Prepare(PrepareContext c) =>
            StockLedger.On
                ? Stage.Partial("每種庫存都有目標量、再訂點和補救方式（海上和港口同一張表）；好幾步的供應鏈（鋰到彈藥箱）還沒人規劃", StockLedger.All.Count)
                : !Fixes.HomeStock.On
                    ? Stage.Partial("只有藥和砲彈有目標量、會去做；鋰到彈藥箱這種好幾步的供應沒人規劃（2.22.2）", 0)
                    : !Fixes.HomeCraft.On
                        ? Stage.Partial("停靠在家時潛水衣、氧氣瓶、焊槍燃料、滅火器、備用燃料棒、電池有目標量，收好散落的、從哨站拿多的；<HomeFixes craft> 關：不會自己做", StockTargets.Rows.Count)
                        : Stage.Partial("停靠在家時潛水衣、氧氣瓶、焊槍燃料、滅火器、備用燃料棒、電池有目標量：收好散落的、從哨站拿多的、再用加工台做（材料只用船上的，不吃救命目標要的）；好幾步的供應鏈（鋰到彈藥箱）還沒人規劃（2.22.2）", StockTargets.Rows.Count);

        /// <summary>
        /// 察覺: 2.22.7 (K1): the stock ledger counts every 5 s and writes each row's level and target every second (StockLedger.Count);
        /// the use rate is this campaign's once a trip was saved (D8), else the labelled default (APPROX A-7.1). With the ledger off:
        /// only the reactor fuel and the machines' slots have a time left; the rest is a count against a fixed minimum (Readiness).
        /// </summary>
        public override Stage Detect(DetectContext c)
        {
            int written = StockLedger.Count(c);
            return StockLedger.On
                ? Stage.Partial("每種庫存都有目標、用量、補救；用量在存過一趟之後才是這個戰役自己的（之前是估計值）", written)
                : Stage.Partial("只有反應爐燃料和機器的槽算剩餘時間；其他都是數量對固定最低值", 0);
        }

        /// <summary>
        /// 應對: ammo runs, lending, tank and cell swaps (TurretAmmo, Lending, Recharge); 2.22.1: the stock targets' move, draw and
        /// craft jobs and the decon bin's runs on the work board (StockTargets). 2.22.7 (K1): the ledger raises its gaps as needs
        /// (StockLedger.Respond) and, at sea in a calm mode, publishes its move and craft jobs (counted here with StockTargets').
        /// </summary>
        public override Stage Respond(RespondContext c)
        {
            StockLedger.Respond(c);
            return Stage.Ran(StockTargets.LiveJobs + StockLedger.LiveJobs);
        }

        /// <summary>善後: storage doesn't know its room: "nowhere to put it" is a console line and a retry minutes later (Storage, FloorSweep).</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("收納不知道還有多少空間：沒有地方收就印一行，幾分鐘後再試", 0);

        /// <summary>
        /// 回報: the checklist says what is short (Readiness); 2.22.7 (K1): with the ledger, the round line 庫存 (gaps, use, what came
        /// back) and, with &lt;StockFixes advisebuy&gt;, the purchase list (what nothing aboard can close, with the store's price).
        /// </summary>
        public override Stage Report(ReportContext c) =>
            !Readiness.Settings.Enabled
                ? Stage.Off("<Readiness enabled> 關：港口不報缺什麼")
                : PurchaseList.On
                    ? Stage.Partial("整備清單說缺什麼、建議買什麼（有商店的前哨站附價格）；不會自己買", 0)
                    : StockLedger.On
                        ? Stage.Partial("整備清單和本回合的庫存行說缺什麼、用掉多少；<StockFixes advisebuy> 關：不列建議購買", 0)
                        : Stage.Partial("整備清單說缺什麼，不說要買多少、什麼時候會用完", 0);
    }
}
