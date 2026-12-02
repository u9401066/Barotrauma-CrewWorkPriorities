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

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                ReportInterval = r.Float("report", 60f, 0f, 600f);
            }
        }
    }
}
