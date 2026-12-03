using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The fire safety settings.</summary>
    internal static partial class FireSafety
    {
        /// <summary>&lt;FireSafety&gt;: how close to a fire the crew goes, and when it gets out.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Stand this far (px) beyond the flames' reach to spray.</summary>
            public static float Standoff = 60f;
            /// <summary>Seconds a bot may stay inside the flames' reach (walking past, say) before it is taken out.</summary>
            public static float Exposure = 1f;
            /// <summary>Seconds it could still take minus the seconds out below which it leaves; also for the way out.</summary>
            public static float EscapeMargin = 5f;
            /// <summary>Below this vitality (%) a bot isn't sent to a fire nor to an overheating reactor in flames.</summary>
            public static float FightVitality = 60f;
            /// <summary>Hands for a fire: enough to put it out within this many seconds (fewer just take longer).</summary>
            public static float FireTime = 20f;
            /// <summary>After being taken out, this many seconds before it goes back in (player orders too).</summary>
            public static float Reentry = 6f;
            /// <summary>An overheating reactor with its controls in the flames: touch them (vanilla switches on the automatic control) and get out.</summary>
            public static bool Touch = true;
            /// <summary>A fire the crew can't win: shut the doors on it once nobody is inside.</summary>
            public static bool Contain = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Standoff = r.Float("standoff", 60f, 0f, 200f);
                Exposure = r.Float("exposure", 1f, 0.5f, 5f);
                EscapeMargin = r.Float("escapemargin", 5f, 2f, 20f);
                FightVitality = r.Float("fightvitality", 60f, 0f, 100f);
                FireTime = r.Float("firetime", 20f, 5f, 120f);
                Reentry = r.Float("reentry", 6f, 0f, 30f);
                Touch = r.Bool("touch", true);
                Contain = r.Bool("contain", true);
            }
        }

        /// <summary>The rules are on (with CWP itself, on the server or in single player).</summary>
        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority;
    }
}
