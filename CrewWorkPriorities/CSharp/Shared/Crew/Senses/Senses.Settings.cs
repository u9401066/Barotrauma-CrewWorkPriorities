namespace CrewWorkPriorities
{
    /// <summary>The senses settings.</summary>
    internal static partial class Senses
    {
        /// <summary>&lt;Senses&gt;: how sound and smoke get around aboard.</summary>
        internal static class Settings
        {
            /// <summary>Off: a sound reaches everyone within its distance, through walls and doors alike (before 2.16.0).</summary>
            public static bool Enabled = true;
            /// <summary>A closed door adds this much distance (px) to a sound's way through it.</summary>
            public static float Doors = 400f;
            /// <summary>Through walls a sound carries this many times less far.</summary>
            public static float Walls = 3f;
            public static bool Smell = true;
            /// <summary>Share of the difference that moves through a fully open door per second.</summary>
            public static float Spread = 0.3f;
            /// <summary>How open a closed door counts for smoke.</summary>
            public static float Leak = 0.02f;
            /// <summary>Smelled from this concentration on (a burning room is 0.3 to 1).</summary>
            public static float SmellAt = 0.05f;
            /// <summary>Share of the smoke that clears per second without a fire.</summary>
            public static float Clear = 0.02f;
            /// <summary>An explosion is heard this many times its damage range away.</summary>
            public static float Blast = 4f;
            /// <summary>Something hitting the hull is heard this far (px; 0 = not at all).</summary>
            public static float Knock = 1500f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Doors = r.Float("doors", 400f, 0f, 5000f);
                Walls = r.Float("walls", 3f, 1f, 100f);
                Smell = r.Bool("smell", true);
                Spread = r.Float("spread", 0.3f, 0.01f, 1f);
                Leak = r.Float("leak", 0.02f, 0f, 1f);
                SmellAt = r.Float("smellat", 0.05f, 0.001f, 1f);
                Clear = r.Float("clear", 0.02f, 0f, 1f);
                Blast = r.Float("blast", 4f, 0f, 50f);
                Knock = r.Float("knock", 1500f, 0f, 10000f);
            }
        }
    }
}
