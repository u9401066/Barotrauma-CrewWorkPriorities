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

        /// <summary>
        /// 應對: the air need (P4, &lt;ShipFixes airneed&gt;), returned as it answers; with it off the suit run still answers
        /// (each bot takes its own suit or air pocket), so the cell says that instead of 關.
        /// </summary>
        public override Stage Respond(RespondContext c)
        {
            var air = Dispatch.AirRespond(c);
            return air.State != StageState.Off ? air
                : Stage.Partial("<ShipFixes airneed> 關：每個人各自搶潛水衣、躲氣袋，空氣倒數不發需求；沒人在水壓到來前撤離或關門保乾（2.22.1）", 0);
        }

        /// <summary>
        /// 善後: a suit taken off goes back to a locker by retries (DivingGear's stow back-off), with no "ready" check; counts the stow leases.
        /// 2.22.5 (K4, with &lt;IncidentFixes recovery&gt;; 2.22.9: suitdeadline retired, always): the checklists' Suits items
        /// still waiting are counted with the stow leases; past suitminutes the wait is 30 s and the nearest locker does.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            Fixes.IncidentRecovery.On
                ? Stage.Partial("事故收尾清單等潛水衣收好；平息後 suitminutes 分鐘內沒收的，重試改 30 秒、最近有空的櫃子也行；這格算收衣租約和還在等的潛水衣項（2.22.5）",
                    DomainCount.Held(WorkKind.StowSuit) + DamageDomain.PendingItems(RecoveryItemKind.Suits))
                : Stage.Partial("脫下的潛水衣靠重試收回櫃子（30 秒到 8 分鐘），沒有「潛水衣已就緒」的確認（2.22.3）", DomainCount.Held(WorkKind.StowSuit));

        /// <summary>回報: air and pressure on the sub alert (P4, &lt;ShipFixes airalert&gt;), returned as it answers; with it off the sub alert still runs without them.</summary>
        public override Stage Report(ReportContext c)
        {
            var alert = SubAlert.AirReport(c);
            return alert.State != StageState.Off ? alert
                : Stage.Partial("<ShipFixes airalert> 關：船況通報沒有空氣和水壓項，時鐘只在主控台", 0);
        }
    }
}
