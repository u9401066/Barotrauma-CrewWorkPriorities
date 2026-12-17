namespace CrewWorkPriorities
{
    /// <summary>任務與事件 (2.22 design §2 row 12), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class MissionDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "任務與事件";

        /// <summary>準備: a mission that brings people back alive gets the medic's "take this along" once a round (Resuscitation.Mission); other missions nothing.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("救人的任務開局時醫官說要帶什麼；其他任務沒有準備", 0);

        /// <summary>察覺: the people a mission depends on are known (Patients.Mission: escortees, hostages, NTME survivors); the mission's goals are not read.</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("認得任務要保住的人（護送、人質、沉船倖存者）；不讀任務目標的狀態", 0);

        /// <summary>應對: passengers are treated like crew and an intruder in their room goes first (Passengers); other missions get the ordinary behaviour.</summary>
        public override Stage Respond(RespondContext c) =>
            Stage.Partial("乘客照船員一樣治療，房裡有入侵者時先保護；其他任務只用一般行為應付", 0);

        /// <summary>善後: no wrap-up of a mission.</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.NotCovered("沒有任務專屬的收尾（2.23）");

        /// <summary>回報: the medic's brief names the mission's survivors (MedBrief); no line on the mission's state.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("醫療回報會提任務要救的人；沒有任務狀態的那一行", 0);
    }
}
