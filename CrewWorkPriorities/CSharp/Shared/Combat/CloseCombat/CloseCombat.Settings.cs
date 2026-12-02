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

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Warn = r.Bool("warn", true);
                MeleeSlots = r.Int("meleeslots", 1, 0, 5);
                FriendlyRisk = r.Float("risk", 0.1f, 0f, 1f);
                PierceFriends = r.Bool("pierce", true);
                FireLine = r.Choice("fireline", "outside", "outside", "all", "off");
                RearAid.Settings.Enabled = r.Bool("rearaid", true);
            }
        }
    }
}
