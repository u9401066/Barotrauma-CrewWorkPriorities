namespace CrewWorkPriorities
{
    /// <summary>經濟 (2.22 design §2 row 9): the 2.22.0 adapter, with 2.22.1's surplus to the station in its Recover.</summary>
    internal sealed class EconomyDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "經濟";

        /// <summary>準備: only medicine (MedicalKnowledge's brief and kit) and extinguishers say whether to buy; docked at home the summary names what home can't fill.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("只有藥和滅火器會說「要買」；停靠自家哨站時摘要列出家裡補不到的；沒有採購清單", 0);

        /// <summary>察覺: money, prices and the stores are never read (no wallet or store code anywhere in CWP).</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.NotCovered("不讀錢、價格、商店庫存（2.23 只給建議）");

        /// <summary>應對: trading is the player's screen; CWP never trades for them.</summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Vanilla("交易是玩家的介面；CWP 不替玩家買賣，也沒有待售堆");

        /// <summary>
        /// 善後: spent things leave by the empties (recycle, scrap, bin: Empties); docked at our station, what the sub holds
        /// above its stock targets moves to the station's storage (Harbor, &lt;HomeFixes surplus&gt;); deconstructing at home
        /// only what players put in the decon bin (P3). Medicine stays aboard.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            !Fixes.Surplus.On
                ? Stage.Partial("用完的東西由空罐回收拿去回收、拆解或丟掉；多出來的東西永遠不離船（<HomeFixes surplus> 關）", 0)
                : Stage.Partial("多出來的東西停靠時搬去哨站（surplus）；拆解只限拆解箱；藥品不搬；離家時多的留在船上", 0);

        /// <summary>回報: no account of what a trip used.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.NotCovered("沒有每趟的消耗帳（2.22.2 庫存帳）");
    }
}
