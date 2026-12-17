namespace CrewWorkPriorities
{
    /// <summary>通訊與回報 (2.22 design §2 row 14), a 2.22.0 adapter: it only reads and states what 2.21.3 has.</summary>
    internal sealed class CommsDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "通訊與回報";

        /// <summary>準備: the 2.21 lines are in three languages (Lines), the older ones Traditional Chinese literals.</summary>
        public override Stage Prepare(PrepareContext c) =>
            Stage.Partial("2.21 起的台詞有三種語言；更早的台詞只有繁中", 0);

        /// <summary>The 2.22.1 note of 察覺 while the players' requests are read (P2): the recipe signal is the optional client script's.</summary>
        private const string RequestsRead = "玩家的聊天要求（!拿、!缺、名字;）有讀；加工台選的配方只有裝了 CWP 客戶端腳本的玩家才會回報（沒有時 !缺 <產品> 照樣可用）";

        /// <summary>
        /// 察覺: what each crew member sees, hears and is told (Awareness), and the radio catch-up (Awareness.CatchUp); 2.22.1:
        /// the players' chat requests are read (PlayerRequests), partly: the fabricator recipe a player picked arrives only
        /// from clients running CWP's Lua.
        /// </summary>
        public override Stage Detect(DetectContext c)
        {
            if (!Awareness.Settings.Enabled) { return Stage.Off("<Awareness enabled> 關：船員什麼都知道（原版）"); }
            return Fixes.Requests.On ? Stage.Partial(RequestsRead, 0) : Stage.Ran(0);
        }

        /// <summary>應對: reports, the sub alert, the speech queue with its budget (Speech, SubAlert).</summary>
        public override Stage Respond(RespondContext c) => Stage.Ran(0);

        /// <summary>善後: a crewmate who missed a radio line catches up on it (Awareness.CatchUp, 2.21.1).</summary>
        public override Stage Recover(RecoverContext c) => Stage.Ran(0);

        /// <summary>回報: the round report and the self check reach the console only (Outcomes, DevTest.LiveCheck); a failing self check repeats every round, without a grade.</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("回合報告和自檢只在主控台，到不了玩家；自檢失敗每回合重複印，沒有分級", 0);
    }
}
