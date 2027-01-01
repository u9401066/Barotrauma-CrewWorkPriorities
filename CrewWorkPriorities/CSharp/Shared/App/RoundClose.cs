using Barotrauma;
#if SERVER
using Barotrauma.Networking;
#endif
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What CWP does when a round ends, once per round: the origin tags, the routes, the report, and the trip and the
    /// campaign's consumption for the save that may follow (<see cref="CampaignSave"/>). LuaCs's "roundEnd" fires at
    /// GameSession.EndRound and again at LoadPreviousSave (the retry after a lost single-player round). 2.25.1: a round that is
    /// left ends here too, where vanilla calls neither: single player's Save &amp; Quit and Quit, closing the game, and a server
    /// that shuts down in mid-round. A hosting player who quits or closes his game does that to the server beside it.
    /// </summary>
    internal static partial class RoundClose
    {
        /// <summary>This round's end was handled.</summary>
        private static ref bool closed => ref Mine.closed;

        internal static Module Register() => new Module("回合收尾")
        {
            Patches = p =>
            {
#if CLIENT
                p.Patch(typeof(GameMain), nameof(GameMain.QuitToMainMenu), typeof(RoundClose), prefix: nameof(QuitPrefix), args: new[] { typeof(bool) });
                p.Patch(typeof(GameMain), nameof(GameMain.OnExiting), typeof(RoundClose), prefix: nameof(ExitPrefix));
#elif SERVER
                p.Patch(typeof(GameServer), nameof(GameServer.Quit), typeof(RoundClose), prefix: nameof(ShutdownPrefix));
#endif
            },
        };

#if CLIENT
        /// <summary>Single player (a multiplayer client's round is the server's): before the save, if there is one.</summary>
        public static void QuitPrefix(bool save) => Left(save, hurry: false);

        /// <summary>Single player: the game is closed in mid-round. Vanilla saves nothing.</summary>
        public static void ExitPrefix() => Left(saves: false, hurry: false);
#elif SERVER
        /// <summary>
        /// The server shuts down (its host left or closed the game, "exit", "restart"): vanilla ends no round and saves nothing. The
        /// host's game waits two seconds, then kills the process (ChildServerRelay.AttemptGracefulShutDown).
        /// </summary>
        public static void ShutdownPrefix() => Left(saves: false, hurry: true);
#endif

        /// <summary>A round is left in the middle.</summary>
        private static void Left(bool saves, bool hurry)
        {
            try
            {
                if (closed || PlayMode.LeftAlone || !Config.IsAuthority || GameMain.GameSession?.IsRunning != true) { return; }
                if (!saves && GameMain.GameSession.Campaign != null) { Log.Key(LogArea.Report, "[CWP 回合] 沒有結束回合就離開，遊戲沒有存檔：路線記憶照記，這一趟的航程和用量不記"); }
                Run(hurry);
            }
            catch (Exception e) { ModLog.Error("RoundClose.Left", e); }
        }

        /// <summary>
        /// The round's end, before the game clears (or saves) it. The routes are what the crew knows about the sub, true whether
        /// the campaign is saved or not. What must be written goes before the report.
        /// </summary>
        internal static void Run(bool hurry = false)
        {
            if (closed || PlayMode.LeftAlone) { return; }
            closed = true;
            // 2.22.7 cold-3 (<HomeFixes endtags>): a round ending docked writes the origin tags before the save and before
            // the end's live check reads them.
            Step("回合結束記原處", HomeScope.RoundEnding);
            // 2.26.0: nobody is saved cut open for an operation that could have waited.
            Step("回合結束縫合", Surgery.RoundEnding);
            Step("路線記憶", RouteBook.RoundEnding);
            Step("錄製求解", WorkBoard.SaveRecord);
            Executor.Trips.SettlePlaces();
            Outcomes.RoundEnded(hurry);
            // 2.23.1: the sites' waypoints as the level made them, after the report has read the counts.
            Step("路網還原", RouteMend.RoundEnding);
            // 2.22.7 recheck 2 (r2a-4): the round's length for the executor's placing baseline, taken at the end.
            Executor.Trips.RoundEnded();
            // 2.22.7 (C0, SPEC-2.22.7 §3.5): the trip's line and the rates (host only; K1).
            Step("航程帳", TripLedger.Close);
            Step("消耗紀錄", ConsumptionFile.Close);
            // 2.22.2 review (runtime-4): the round's report lines reach the log file now, not at the next round's first bot.
            LogFile.Flush();
        }

        private static void Step(string what, Action run)
        {
            try { run(); }
            catch (Exception e) { ModLog.Error(what, e); }
        }
    }
}
