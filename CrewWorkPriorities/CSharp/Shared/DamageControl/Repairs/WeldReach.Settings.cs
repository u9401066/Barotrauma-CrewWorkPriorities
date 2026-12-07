namespace CrewWorkPriorities
{
    /// <summary>The weld reach's settings.</summary>
    internal static partial class WeldReach
    {
        /// <summary>&lt;WeldReach&gt;: breaches vanilla's welders count as out of reach.</summary>
        internal static class Settings
        {
            /// <summary>Off: vanilla's reach; a gap out of reach is only put down bot by bot (<see cref="WeldWatch"/>, held after two tries each).</summary>
            public static bool Enabled = true;
            /// <summary>Water that gets deep enough to swim up within this many seconds is waited for (0: never waited for).</summary>
            public static float MaxWait = 90f;
            /// <summary>A foam grenade for a breach nothing else reaches (a crisis only, and only with &lt;FoamGrenade&gt; on).</summary>
            public static bool Foam = true;
            /// <summary>Someone in a diving suit welds it from outside the hull when nothing inside works.</summary>
            public static bool Outside = true;
            /// <summary>No going outside with a hostile no turret covers within this many metres of the breach.</summary>
            public static float Clear = 20f;
            /// <summary>No going outside while the sub moves faster than this (metres a second).</summary>
            public static float MaxSpeed = 1.5f;
            /// <summary>A breach left alone is looked at again after this many seconds.</summary>
            public static float Recheck = 600f;
            /// <summary>No welding from a spot inside a known hazard (radiation, a discharge coil…; &lt;Hazards&gt;).</summary>
            public static bool Hazards = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                MaxWait = r.Float("maxwait", 90f, 0f, 600f);
                Foam = r.Bool("foam", true);
                Outside = r.Bool("outside", true);
                Clear = r.Float("clear", 20f, 0f, 100f);
                MaxSpeed = r.Float("maxspeed", 1.5f, 0f, 20f);
                Recheck = r.Float("recheck", 600f, 30f, 3600f);
                Hazards = r.Bool("hazards", true);
            }
        }
    }
}
