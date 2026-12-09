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
                Config.PollForChanges();
                // 2.21.0: the work board's queued grants, parks and ends for this bot, at this safe point (before its modules).
                WorkBoard.Apply(__instance, ___character);
                // Every feature's per-bot hook, in order, each isolated from the others' errors (see Modules).
                Modules.Tick(__instance, ___character);
            }
            catch (Exception e) { ModLog.Error("SortObjectives", e); }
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
