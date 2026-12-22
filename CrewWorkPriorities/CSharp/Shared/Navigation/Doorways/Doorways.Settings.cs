using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The doorway settings.</summary>
    internal static partial class Doorways
    {
        /// <summary>&lt;Doorways&gt;: bots wait for others at hatches, and close ways out left open.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Courtesy = true;
            public static bool Patrol = true;
            /// <summary>The last bot through closes it.</summary>
            public static bool CloseBehind = true;
            /// <summary>Open with nobody using it this long: someone goes and closes it.</summary>
            public static float Delay = 20f;
            public static float Priority = 45f;
            /// <summary>2.23.1: idle bots spread over the rooms and don't stand on ladders or in doorways (IdleRooms).</summary>
            public static bool IdleSpread = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Courtesy = r.Bool("courtesy", true);
                Patrol = r.Bool("patrol", true);
                CloseBehind = r.Bool("closebehind", true);
                Delay = r.Float("delay", 20f, 3f, 600f);
                Priority = r.Priority("priority", 45f);
                IdleSpread = r.Bool("idlespread", true);
            }
        }
    }
}
