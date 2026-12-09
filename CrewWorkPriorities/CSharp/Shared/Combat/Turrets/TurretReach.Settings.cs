namespace CrewWorkPriorities
{
    /// <summary>The far-fire settings.</summary>
    internal static partial class TurretReach
    {
        /// <summary>&lt;FarFire&gt;: far fire on or off (off = 2.20.7), how soon a hostile must arrive, the water drag, the railgun's bar.</summary>
        internal static class Settings
        {
            /// <summary>
            /// Off: AIRange is never raised and the trigger is 2.20.7's (the round-only legacy switch: cwp_board legacy sets
            /// it false for the round).
            /// </summary>
            public static bool Enabled = true;
            /// <summary>A hostile is far-fired only when it reaches the hull within this many seconds (Gunnery's arrival).</summary>
            public static float Arrival = 25f;
            /// <summary>Share of a kinetic round's raw travel (speed × life) counted as its reach (water drag).</summary>
            public static float Drag = 0.6f;
            /// <summary>The railgun far-fires only at a hostile of at least this weight (Gunnery's threat weight), or at a boss.</summary>
            public static float Railgun = 2f;

            /// <summary>Reads &lt;FarFire&gt;; a missing element or attribute keeps the default.</summary>
            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Arrival = r.Float("arrival", 25f, 5f, 120f);
                Drag = r.Float("drag", 0.6f, 0.2f, 1f);
                Railgun = r.Float("railgun", 2f, 0f, 10f);
                // The reach depends on the drag: derive it again.
                reachCache.Clear();
            }
        }
    }
}
