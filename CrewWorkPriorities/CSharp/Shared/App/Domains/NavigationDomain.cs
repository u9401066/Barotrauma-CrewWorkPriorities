namespace CrewWorkPriorities
{
    /// <summary>
    /// 推進、航行、聲納、值更 (2.22 design §2 row 4), a 2.22.0 adapter: it only reads. Respond is the ascend (P4's hook,
    /// decision D2); the other cells state what 2.21.3 has.
    /// </summary>
    internal sealed class NavigationDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "航行";

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.2 V5): the helm's one writer (the helm watch in Navigation/Helm/: the hold, the ascend, the
        /// steering); CWP120 checks that Steering's autopilot and target are written nowhere else.
        /// </summary>
        public override ShipWrites Writes => ShipWrites.Helm;

        /// <summary>準備: the departure check (Departure) looks at doors, crew, fire, breaches, the reactor, batteries and extinguishers, not engines, ballast pumps or sonar.</summary>
        public override Stage Prepare(PrepareContext c) =>
            !Departure.Settings.Enabled
                ? Stage.Off("<Departure enabled> 關：離港不做安全檢查")
                : Stage.Partial("離港檢查看門、人、火、破洞、反應爐、電池、滅火器，不看引擎、壓載泵、聲納", 0);

        /// <summary>察覺: hostiles are known from the sonar, periscopes, crew outside or a noise (Gunnery); nobody watches the depth against the crush depth.</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("敵人靠聲納、潛望鏡、船外的人或聽到才知道；沒人看深度和離壓壞深度還有多遠", 0);

        /// <summary>
        /// 應對: the ascend when the sub sinks and nobody steers (P4, &lt;ShipFixes ascend&gt;), returned as it answers; with the
        /// ascend off (its switch) the helm watch's hold still runs, so the cell says that instead of 關.
        /// </summary>
        public override Stage Respond(RespondContext c)
        {
            var ascend = HelmWatch.AscendStage(c);
            if (ascend.State != StageState.Off || !HelmWatch.Settings.Enabled) { return ascend; }
            return Stage.Partial("<ShipFixes ascend> 關：只會原地待命；下沉時不上浮、不閃避、不繼續開", 0);
        }

        /// <summary>善後: after a collision only vanilla's repairs; course and trim are not restored.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Vanilla("撞擊後只有原版的報修；航向和配平沒人恢復");

        /// <summary>回報: the helm watch says it holds the sub (HelmWatch); depth, sink rate and the crush margin are not told to whoever steers.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("掌舵的 bot 只說它去把船停穩；不向開船的人報深度、下沉速度、離壓壞深度多遠", 0);
    }
}
