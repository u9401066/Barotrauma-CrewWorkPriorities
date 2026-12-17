namespace CrewWorkPriorities
{
    /// <summary>
    /// 維生 (air and lethal pressure, 2.22 design §2 row 1), a 2.22.0 adapter: it only reads. Detect copies the damage-control
    /// air clocks and the suit run's pressure forecast into the ledger (P2's writers); Respond and Report are the air need and
    /// the air alert (P4's hooks); Prepare and Recover state what 2.21.3 has.
    /// </summary>
    internal sealed class LifeSupportDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "維生";

        /// <summary>準備: the port checklist (Readiness) only reports short suits and oxygen tanks.</summary>
        public override Stage Prepare(PrepareContext c) =>
            !Readiness.Settings.Enabled
                ? Stage.Off("<Readiness enabled> 關：港口不報潛水衣和氧氣瓶")
                : Stage.Partial("潛水衣和氧氣瓶不夠只在停靠前哨站時報（整備清單），不補、不分艙預置（2.22.2）", 0);

        /// <summary>察覺: each occupied room's air and each lethal-pressure forecast into the ledger (P2's writers).</summary>
        public override Stage Detect(DetectContext c) => Stage.Ran(DamageControl.LedgerAir(c) + SuitRun.LedgerPressure(c));

        /// <summary>應對: the air need (P4, &lt;ShipFixes airneed&gt;), returned as it answers.</summary>
        public override Stage Respond(RespondContext c) => Dispatch.AirRespond(c);

        /// <summary>善後: a suit taken off goes back to a locker by retries (DivingGear's stow back-off), with no "ready" check; counts the stow leases.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("脫下的潛水衣靠重試收回櫃子（30 秒到 8 分鐘），沒有「潛水衣已就緒」的確認（2.22.3）", DomainCount.Held(WorkKind.StowSuit));

        /// <summary>回報: air and pressure on the sub alert (P4, &lt;ShipFixes airalert&gt;), returned as it answers.</summary>
        public override Stage Report(ReportContext c) => SubAlert.AirReport(c);
    }
}
