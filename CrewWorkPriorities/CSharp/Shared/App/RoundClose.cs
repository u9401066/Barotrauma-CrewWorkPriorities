using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What CWP does when a round ends, once per round: the origin tags, the report, the routes, the trip and the campaign's
    /// consumption. LuaCs's "roundEnd" fires at GameSession.EndRound and again at LoadPreviousSave (the retry after a lost
    /// single-player round); 2.25.1: vanilla's Save &amp; Quit and Quit leave a single-player round without either, so they end
    /// it here first (before the save is written).
    /// </summary>
    internal static class RoundClose
    {
        /// <summary>This round's end was handled.</summary>
        private static bool closed;

        internal static Module Register() => new Module("回合收尾")
        {
            Reset = () => closed = false,
#if CLIENT
            Patches = p => p.Patch(typeof(GameMain), nameof(GameMain.QuitToMainMenu), typeof(RoundClose), prefix: nameof(QuitPrefix), args: new[] { typeof(bool) }),
#endif
        };

#if CLIENT
        /// <summary>Single player only: a multiplayer client's round is the server's to end.</summary>
        public static void QuitPrefix()
        {
            try { if (Config.IsAuthority && GameMain.GameSession?.IsRunning == true) { Run(); } }
            catch (System.Exception e) { ModLog.Error("RoundClose.Quit", e); }
        }
#endif

        /// <summary>The round's end, before the game clears (or saves) it.</summary>
        internal static void Run()
        {
            if (closed || PlayMode.LeftAlone) { return; }
            closed = true;
            // 2.22.7 cold-3 (<HomeFixes endtags>): a round ending docked writes the origin tags before the save and before
            // the end's live check reads them.
            try { HomeScope.RoundEnding(); }
            catch (System.Exception e) { ModLog.Error("回合結束記原處", e); }
            Outcomes.RoundEnded();
            // 2.23.1: the sites' waypoints as the level made them, after the report has read the counts.
            try { RouteMend.RoundEnding(); }
            catch (System.Exception e) { ModLog.Error("路網還原", e); }
            try { RouteBook.RoundEnding(); }
            catch (System.Exception e) { ModLog.Error("路線記憶", e); }
            // 2.22.7 recheck 2 (r2a-4): the round's length for the executor's placing baseline, taken at the end.
            Executor.Trips.RoundEnded();
            // 2.22.7 (C0, SPEC-2.22.7 §3.5): the trip's line and the rates, after the round's report (host only; K1).
            try { TripLedger.Close(); }
            catch (System.Exception e) { ModLog.Error("航程帳", e); }
            try { ConsumptionFile.Save(); }
            catch (System.Exception e) { ModLog.Error("消耗紀錄寫入", e); }
            // 2.22.2 review (runtime-4): the round's report lines reach the log file now, not at the next round's first bot.
            LogFile.Flush();
        }
    }
}
