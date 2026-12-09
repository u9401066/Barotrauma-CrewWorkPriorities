using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The hazard settings.</summary>
    internal static partial class Hazards
    {
        /// <summary>&lt;Hazards&gt;: what escorts and other bots keep out of in wrecks, ruins, beacon stations…</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool Fire = true;
            public static bool Pressure = true;
            public static bool Traps = true;
            public static bool Turrets = true;
            public static bool Learn = true;
            /// <summary>Seconds a place where something hurt someone (or a coil discharged) is kept clear of.</summary>
            public static float Memory = 60f;
            /// <summary>Not deeper than the suit takes, less this (metres).</summary>
            public static float DepthMargin = 50f;
            /// <summary>Our own sub is watched for items that irradiate whoever is near (2.20.1).</summary>
            public static bool Aboard = true;
            /// <summary>A bot with this much radiation sickness goes into a known source's reach for nothing but an order or its own escape.</summary>
            public static float Dose = 50f;
            /// <summary>
            /// 2.21.1: aboard, not only radiation: whatever an item gives everyone near it that costs vitality (or leads to
            /// something that does: Ignis Latex), with the container that stops it and the suit that keeps it off; nothing
            /// is stowed, moved or taken from a source, and a patient down in its reach is dragged out first. Off: as 2.21.0.
            /// </summary>
            public static bool Emitters = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Fire = r.Bool("fire", true);
                Pressure = r.Bool("pressure", true);
                Traps = r.Bool("traps", true);
                Turrets = r.Bool("turrets", true);
                Learn = r.Bool("learn", true);
                Memory = r.Float("memory", 60f, 5f, 600f);
                DepthMargin = r.Float("depthmargin", 50f, 0f, 500f);
                Aboard = r.Bool("aboard", true);
                Dose = r.Float("dose", 50f, 0f, 200f);
                Emitters = r.Bool("emitters", true);
            }
        }
    }
}
