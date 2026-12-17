namespace CrewWorkPriorities
{
    /// <summary>船員管理 (who does what, 2.22 design §2 row 13): it reads and states what 2.21.3 has, and 2.22.1's sub watch, home jobs and rest.</summary>
    internal sealed class CrewDomain : ShipDomain
    {
        /// <summary>The domain's name in the matrix.</summary>
        public override string Name => "船員管理";

        /// <summary>
        /// 準備: no shifts; 2.22.1 (&lt;HomeFixes rest&gt;) the crew rests aboard once the home backlog is empty while docked; the
        /// sequence search and park-and-resume only for crews up to &lt;Board smallcrew&gt; (6) bots.
        /// </summary>
        public override Stage Prepare(PrepareContext c) =>
            Fixes.HomeRest.On
                ? Stage.Partial("沒有輪班；只有停靠在家、家裡的事做完時才回船上休息（rest）；排程（依序排工、暫停再接）只在 bot 不超過 smallcrew（預設 6）時用", 0)
                : Stage.Partial("沒有輪班和休息；排程（依序排工、暫停再接）只在 bot 不超過 smallcrew（預設 6）時用", 0);

        /// <summary>察覺: the roster each second (who is free, what players do: Roster, PlayerWatch); the hull chart and the room-by-room search judge reach separately.</summary>
        public override Stage Detect(DetectContext c) =>
            Stage.Partial("名冊每秒更新誰有空、玩家在做什麼；海圖和逐間搜尋各自判斷走不走得到", 0);

        /// <summary>
        /// 應對: the board grants leases; chores still pick their own bot and register an Errand (RosterSweep, ttl 1e6) the
        /// board can't weigh. 2.22.1: docked at home the sub watch (Keep, &lt;HomeFixes watch&gt;) and the home jobs and the
        /// players' deliveries (Restock, Deliver, &lt;HomeFixes loop&gt;) are granted by the board by value. Counts every live
        /// lease (the Keep and home leases among them).
        /// </summary>
        public override Stage Respond(RespondContext c) =>
            !WorkBoard.Active
                ? Stage.Off("工作板沒開（<Board> 關，或本回合出錯停用）：各功能照 2.20.7 自己挑人")
                : Fixes.DockedLoop.On && Fixes.HomeWatch.On
                    ? Stage.Partial("雜務自己挑人再登記成差事（Errand），工作板沒辦法權衡；停靠在家時留船值班（keep）、家裡的工作和送給玩家（restock、deliver）由工作板照價值分派", Leases.Count)
                : Fixes.DockedLoop.On
                    ? Stage.Partial("雜務自己挑人再登記成差事（Errand），工作板沒辦法權衡；家裡的工作和送給玩家（restock、deliver）由工作板分派，留船值班關了（照 <Home subwatch>）", Leases.Count)
                : Fixes.HomeWatch.On
                    ? Stage.Partial("雜務自己挑人再登記成差事（Errand），工作板沒辦法權衡；停靠在家時留船值班（keep）由工作板分派，家裡的工作關了", Leases.Count)
                    : Stage.Partial("雜務自己挑人再登記成差事（Errand），工作板沒辦法權衡", Leases.Count);

        /// <summary>善後: a hand-over (Relief) only for the turret watch and the reactor warden (WorkBoard).</summary>
        public override Stage Recover(RecoverContext c) =>
            Stage.Partial("交接（Relief）只有砲塔值更和管爐人；其他工作做到一半換人沒有交接", 0);

        /// <summary>回報: who does what only in the console (cwp_board, cwp_status); the radio says when hands are short (&lt;Board backlog&gt;).</summary>
        public override Stage Report(ReportContext c) =>
            Stage.Partial("誰在做什麼只在主控台（cwp_board、cwp_status）；人手不足時無線電說一句", 0);
    }
}
