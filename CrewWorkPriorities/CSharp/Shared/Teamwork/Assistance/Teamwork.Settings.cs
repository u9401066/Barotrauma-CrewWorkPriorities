using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The teamwork settings.</summary>
    internal static partial class Teamwork
    {
        /// <summary>&lt;Teamwork&gt;: which kinds of help the crew gives each other.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool TakeOver = true;
            public static bool Supply = true;
            public static bool Stretcher = true;
            public static bool ClearPath = true;
            public static bool MedicSupply = true;
            public static bool AmmoShare = true;
            /// <summary>2.25.2: a crewmate or player down in a friendly outpost we are docked to is carried aboard.</summary>
            public static bool Ashore = true;
            /// <summary>Takeover: the helper's chance of success must be at least this much higher (0..1).</summary>
            public static float SkillGap = 0.25f;
            /// <summary>How far a helper may be (pixels; set in metres).</summary>
            public static float Range = 3000f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                TakeOver = r.Bool("takeover", true);
                Supply = r.Bool("supply", true);
                Stretcher = r.Bool("stretcher", true);
                ClearPath = r.Bool("clearpath", true);
                MedicSupply = r.Bool("medicsupply", true);
                AmmoShare = r.Bool("ammoshare", true);
                Ashore = r.Bool("ashore", true);
                SkillGap = r.Float("skillgap", 25f, 5f, 80f) / 100f;
                Range = r.Float("range", 30f, 5f, 100f) * 100f;
            }
        }
    }
}
