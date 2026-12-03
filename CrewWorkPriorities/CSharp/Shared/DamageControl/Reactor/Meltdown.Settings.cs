using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The meltdown settings.</summary>
    internal static partial class Meltdown
    {
        /// <summary>&lt;Meltdown&gt;: who still goes to an overheating reactor, and getting out of its blast.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Leave this far (px) beyond the blast's reach (reactor.xml: 750), and wait in a room whose middle is that far out.</summary>
            public static float Margin = 250f;
            /// <summary>Nobody can safely save it yet: leave this many seconds before the walk out (times 1.5) would be too late.</summary>
            public static float Lead = 10f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Margin = r.Float("margin", 250f, 0f, 1000f);
                Lead = r.Float("lead", 10f, 0f, 60f);
            }
        }

        /// <summary>The rules are on (with CWP itself, on the server or in single player).</summary>
        internal static bool On => Settings.Enabled && Config.Enabled && Config.IsAuthority;
    }
}
