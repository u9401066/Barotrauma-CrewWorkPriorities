using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// CWP's one clock (2.25.1): game seconds that stand still while the game is paused (single player: the pause menu, the
    /// console, the window without focus), so a job isn't "stuck", a question isn't unanswered and nobody is "out too long" in a
    /// break. On a server nothing pauses and it is vanilla's TotalTime. Vanilla's TotalTime runs on in a pause (lint R41: read
    /// here only); its fields kept in that clock are asked through <see cref="Since"/>.
    /// </summary>
    internal static class GameClock
    {
        public static double Now => Timing.TotalTimeUnpaused;

        /// <summary>
        /// For what goes on in a pause: the console's line budget and repeat window (commands are typed in the paused console), and
        /// the names looked up while a menu is open in the lobby. Never for what the crew does.
        /// </summary>
        public static double Real => Timing.TotalTime;

        /// <summary>Seconds since a moment vanilla noted in its TotalTime (Entity.SpawnTime, Character.LastDamageTime); a pause counts.</summary>
        public static double Since(double vanilla) => Timing.TotalTime - vanilla;
    }
}
