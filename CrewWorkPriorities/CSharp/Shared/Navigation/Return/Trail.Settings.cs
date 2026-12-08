using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The return route settings.</summary>
    internal static partial class Trail
    {
        /// <summary>&lt;Trail&gt;: bots out in the water swim the recorded way back when the sub is out of sight.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Seconds between "still on my way" radio reports (0 = only when stuck or back).</summary>
            public static float ReportInterval = 60f;
            /// <summary>Coming aboard ends in a proper room, not in the hatch shaft or airlock it came in by (false: done in any room).</summary>
            public static bool Settle = true;

            /// <summary>Reads &lt;Trail&gt;.</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                ReportInterval = r.Float("report", 60f, 0f, 600f);
                Settle = r.Bool("settle", true);
            }
        }
    }
}
