namespace CrewWorkPriorities
{
    /// <summary>
    /// 醫療 (vanilla and Neurotrauma, 2.22 design §2 row 6), a 2.22.0 adapter: it only reads. Recover is the casualty machine
    /// (P4's hook); the other cells state what 2.21.3 has.
    /// </summary>
    internal sealed class MedicalDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "醫療";

        /// <summary>準備: only medics make medicine, in peace; a step that fails makes that medicine wait one to five minutes (MedicalCrafting).</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("只有醫官在平時做藥；某一樣做失敗就等 1 到 5 分鐘再試", 0);

        /// <summary>察覺: triage, the forecast, the ward round and the watch (Triage, Rounds, Watch).</summary>
        public override Stage Detect(DetectContext c) => Stage.Ran(0);

        /// <summary>
        /// 應對: first aid, the ward round, the stretcher, surgery and the outside rescue each decide for a patient and give
        /// their own reason; no one care plan (2.22.4). Counts the treat, carry, seek-care and self-care leases.
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("急救、巡房、擔架、手術、船外救援各自決定、各給理由；沒有一張統一的照顧計畫（2.22.4）",
                DomainCount.Held(WorkKind.Treat, WorkKind.Carry, WorkKind.SeekCare, WorkKind.SelfCare));

        /// <summary>
        /// 善後: the casualty machine (P4, &lt;CareFixes casualtymachine&gt;), returned as it answers; with it off the 2.21.3
        /// return to work still runs, so the cell says that instead of 關.
        /// </summary>
        public override Stage Recover(RecoverContext c)
        {
            var machine = Casualty.RecoverStage(c);
            return machine.State != StageState.Off ? machine
                : Stage.Partial("<CareFixes casualtymachine> 關：傷兵照 2.21.3 回去工作（只有徵象那條路等 10 秒），可能 1 秒內來回", 0);
        }

        /// <summary>回報: the medical report (MedBrief): what each patient has, what will be used or is missing.</summary>
        public override Stage Report(ReportContext c) =>
            !MedBrief.Settings.Enabled ? Stage.Off("<MedReport enabled> 關：不做醫療回報") : Stage.Ran(0);
    }
}
