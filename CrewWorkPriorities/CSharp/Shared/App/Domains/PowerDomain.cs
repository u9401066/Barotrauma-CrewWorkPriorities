namespace CrewWorkPriorities
{
    /// <summary>
    /// 電力、反應爐、燃料 (2.22 design §2 row 3), a 2.22.0 adapter: it only reads. Detect copies the battery clock into the
    /// ledger (P2's writer); the other cells state what 2.21.3 has.
    /// </summary>
    internal sealed class PowerDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "電力";

        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.10): the reactor's controls and the batteries' charge (CWP120 checks the write points).</summary>
        public override ShipWrites Writes => ShipWrites.Reactor | ShipWrites.Batteries;

        /// <summary>準備: spare rods only on the port checklist (Readiness); the departure check only says batteries below 40 % (Departure.LowBattery).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("備用燃料棒只在整備清單報；離港只說電池低於 40%，沒有出航時的電量目標", 0);

        /// <summary>
        /// 察覺: the batteries and what power keeps going, into the ledger (P2's writer). 2.22.3 (K4, &lt;ShipFixes starvedwhy&gt;):
        /// every important load that is on but under-volted gets one cause (DamageControl.Starved); the causes per load and
        /// their count are in the [CWP 電力] lines and the round line (a note is a literal, CWP200). 2.22.6.1 (R1, selfcheck-3):
        /// the cell's count is the ledger's writes only (the matrix check compares it with the ledger; the starved loads are
        /// no ledger entries). Partial: nothing turns a cause into work (2.22.8). Off: 2.22.2's cell.
        /// </summary>
        public override Stage Detect(DetectContext c) =>
            Fixes.StarvedWhy.On
                ? Stage.Partial("電池時鐘進帳本；開著但沒電的重要負載各找一個原因（沒電源、電源停、過載、斷線、繼電器、開關關著、不明），原因和台數在 [CWP 電力] 和回合行；只診斷，不派工作（2.22.8）",
                    DamageControl.LedgerPower(c))
                : Stage.Partial("電池時鐘進帳本；只算壞掉的電箱，「開著但沒電」只在事件印一行（2.22.1 分類原因）", DamageControl.LedgerPower(c));

        /// <summary>
        /// 應對: four hands on the reactor (vanilla's operate order, DamageControl.Reactor's take-over, ReactorFuel's warden,
        /// Meltdown's evacuation); a dead junction box on the way to a pump or oxygen generator goes first (DamageControl.Power);
        /// a load starved for another reason has nobody. Counts the warden's leases.
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("反應爐有四個主人（原版、損管接手、管爐人、熔毀撤離）；壞電箱擋住泵浦和製氧機時先修，其他原因缺電沒人處理",
                DomainCount.Held(WorkKind.Fuel));

        /// <summary>
        /// 善後: spent rods go to the empties (Empties); nobody checks that the batteries charge again after an outage.
        /// 2.22.5 (K4, recovery): after a blackout during an incident the checklist reports batteries below target and a
        /// reactor left on manual (report only; the reactor's single owner is 2.22.8), counted as those items still listed.
        /// </summary>
        public override Stage Recover(RecoverContext c) =>
            Fixes.IncidentRecovery.On
                ? Stage.Partial("用完的燃料棒由空罐回收處理；事故中斷過電的，收尾清單回報電池沒充回目標、反應爐還在手動（只報不修，2.22.8）；這格算還在列的電力項",
                    DamageDomain.PendingItems(RecoveryItemKind.Power))
                : Stage.Partial("用完的燃料棒由空罐回收處理；斷電之後沒人確認電池有沒有充回來", 0);

        /// <summary>
        /// 回報: fuel is reported well (ReactorFuel, the checklist), a dead junction box cutting pumps off is said
        /// (DamageControl.Power); 2.22.3 (K4): a starved load's cause is a console line and in the round line, not said to the
        /// crew; the battery clock is not reported.
        /// </summary>
        public override Stage Report(ReportContext c) =>
            Fixes.StarvedWhy.On
                ? Stage.Partial("燃料和壞電箱斷電有報；缺電負載的原因只在主控台（[CWP 電力]、回合行），不對船員說；電池時鐘不報", 0)
                : Stage.Partial("燃料和壞電箱斷電有報；電池時鐘、其他原因缺電的負載不報", 0);
    }
}
