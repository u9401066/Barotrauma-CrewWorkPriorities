using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The triage settings.</summary>
    internal static partial class Triage
    {
        /// <summary>&lt;Triage&gt;: patients are ranked by how long they have left.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            /// <summary>Passing out within this many seconds is urgent whatever the vitality now.</summary>
            public static float Soon = 60f;
            /// <summary>How far ahead the forecast looks; dying within it goes before everything that isn't.</summary>
            public static float Horizon = 180f;
            /// <summary>Neurotrauma's vital signs count whatever the vitality (Triage.Neurotrauma.cs); off: vitality alone, as before 2.20.0.</summary>
            public static bool Vitals = true;
            /// <summary>2.20.7: in arrest, Neurotrauma's hypoxemia and the brain damage it makes are run ahead too (Triage.Arrest.cs); off: vanilla's rules only.</summary>
            public static bool Arrest = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Soon = r.Float("soon", 60f, 10f, 300f);
                Horizon = r.Float("horizon", 180f, 60f, 600f);
                Vitals = r.Bool("vitals", true);
                Arrest = r.Bool("arrest", true);
            }
        }
    }
}
