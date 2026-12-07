using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The close combat settings.</summary>
    internal static partial class CloseCombat
    {
        /// <summary>
        /// &lt;CloseCombat&gt;: hold swings/shots while a crewmate is in the way, limit melee bots per enemy, hold fire that
        /// can't land (rearaid on the same element: <see cref="RearAid.Settings"/>).
        /// </summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Warn = true;
            /// <summary>Melee bots per enemy (0 = no limit).</summary>
            public static int MeleeSlots = 1;
            public static float FriendlyRisk = 0.1f;
            public static bool PierceFriends = true;
            /// <summary>Hold fire unless the round can land: "outside" (bot or enemy in open water), "all", "off".</summary>
            public static string FireLine = "outside";
            /// <summary>Bots firing at one hostile inside the sub at a time (0 = no limit); the one it is on always may.</summary>
            public static int RoomShooters = 2;
            /// <summary>This many of the crew in the shooter's and the hostile's rooms are a crowd (0 = never): the stricter rules below.</summary>
            public static int CrowdAt = 3;
            /// <summary>In a crowd: the accepted chance per second of a wasted round on a crewmate (rounds through a crewmate aren't accepted there).</summary>
            public static float CrowdRisk = 0.02f;
            /// <summary>A repair tool isn't a weapon while a crewmate shares the room.</summary>
            public static bool ToolsDown = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Warn = r.Bool("warn", true);
                MeleeSlots = r.Int("meleeslots", 1, 0, 5);
                FriendlyRisk = r.Float("risk", 0.1f, 0f, 1f);
                PierceFriends = r.Bool("pierce", true);
                FireLine = r.Choice("fireline", "outside", "outside", "all", "off");
                RoomShooters = r.Int("roomshooters", 2, 0, 5);
                CrowdAt = r.Int("crowd", 3, 0, 10);
                CrowdRisk = r.Float("crowdrisk", 0.02f, 0f, 1f);
                ToolsDown = r.Bool("toolsdown", true);
                RearAid.Settings.Enabled = r.Bool("rearaid", true);
            }
        }
    }
}
