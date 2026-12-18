using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>The beat of the whole mod: every time vanilla re-ranks a bot's work, each feature gets its turn (<see cref="Modules.Tick"/>).</summary>
    internal static class Heartbeat
    {
        internal static Module Register() => new Module("主迴圈")
        {
            Patches = p => p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.SortObjectives), typeof(Heartbeat), prefix: nameof(SortObjectivesPrefix), postfix: nameof(SortObjectivesPostfix))
        };

        public static void SortObjectivesPrefix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (!Config.IsAuthority) { return; }
                // 2.22.4 (§11 T1): the Heartbeat's CWP part counts toward the frame's CWP time (nesting-safe, K1).
                Perf.FrameMark.Open();
                try { Beat(__instance, ___character); }
                finally { Perf.FrameMark.Close(); }
            }
            catch (Exception e) { ModLog.Error("SortObjectives", e); }
        }

        /// <summary>The Heartbeat's CWP part for one bot: settings poll, log and mod-list polls, the board's queue, the modules.</summary>
        private static void Beat(AIObjectiveManager manager, Character character)
        {
            Config.PollForChanges();
            // 2.22.2 (K1, §9.1): <Board log="all"> opens the Board area's detail lines; the log file's buffer goes out once a second.
            LogConsole.BoardAll = WorkBoard.Settings.Log == "all";
            LogFile.Tick();
            // 2.22.2 (K1, §11.1): a client who manages the server and connected since is told about missing mods.
            ModList.Tick();
            // 2.21.0: the work board's queued grants, parks and ends for this bot, at this safe point (before its modules).
            WorkBoard.Apply(manager, character);
            // Every feature's per-bot hook, in order, each isolated from the others' errors (see Modules).
            Modules.Tick(manager, character);
        }

        public static void SortObjectivesPostfix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (Config.Trace && Config.IsAuthority)
                {
                    long started = Perf.Begin();
                    Reports.Trace(__instance, ___character);
                    Perf.End(Perf.Trace, started);
                }
            }
            catch (Exception e) { ModLog.Error("Trace", e); }
            try
            {
                if (Config.Trace && Config.IsAuthority)
                {
                    long started = Perf.Begin();
                    Incidents.Update();
                    Perf.End(Perf.IncidentLog, started);
                }
            }
            catch (Exception e) { ModLog.Error("Incidents", e); }
        }
    }
}
