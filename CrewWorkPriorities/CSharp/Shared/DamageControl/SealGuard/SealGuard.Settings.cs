using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The seal guard's settings.</summary>
    internal static partial class SealGuard
    {
        /// <summary>&lt;SealGuard&gt;: who is sent to seal which breached room, and how many.</summary>
        internal static class Settings
        {
            /// <summary>Off: everything as before (breaches start damage control whatever they lead to, one welder per breach, no danger rule).</summary>
            public static bool Enabled = true;
            /// <summary>A hostile outside within this many metres of a breach counts as at it (0: only hostiles inside count).</summary>
            public static float Reach = 4f;
            /// <summary>Welders for a room whose breaches only cost buoyancy (a ballast tank, an airlock); one more while the buoyancy is at risk.</summary>
            public static int Ballast = 1;
            /// <summary>Welders for a dry room, and for a big one (<see cref="BigArea"/> m² or more).</summary>
            public static int Room = 2, BigRoom = 3;
            public static float BigArea = 25f;
            /// <summary>Welders on guarded rooms ship-wide (vanilla lets nobody join when more than five others are on the leaks).</summary>
            public static int Total = 6;
            /// <summary>
            /// A room whose clock is under this many seconds can't wait: with a hostile there armed welders go anyway, and it
            /// takes a welder per breach (up to five) whatever its size and the ship-wide number.
            /// </summary>
            public static float Force = 90f;
            /// <summary>
            /// With the sub itself about to be lost within <see cref="Force"/> seconds (buoyancy, depth, the last dry rooms) and
            /// nobody armed able to go for this many seconds, unarmed welders go too (0: never). A single room filling never
            /// sends anyone unarmed: the crew calls for help.
            /// </summary>
            public static float LastResort = 15f;
            /// <summary>A dry room held back by a hostile this many seconds counts as out of time: armed welders go in (0: never).</summary>
            public static float MaxWait = 120f;
            /// <summary>2.26.0: in the quiet part of a fight one bot seals a ballast tank or airlock with nothing hostile near (off: they wait until it is over).</summary>
            public static bool CalmBallast = true;
            /// <summary>The buoyancy is at risk when the sub loses it (or its depth) within this many seconds.</summary>
            public static float Buoyancy = 300f;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                Reach = r.Float("reach", 4f, 0f, 15f);
                Ballast = r.Int("ballastwelders", 1, 1, 3);
                Room = r.Int("roomwelders", 2, 1, 5);
                BigRoom = System.Math.Max(Room, r.Int("bigroomwelders", 3, 1, 5));
                BigArea = r.Float("bigroom", 25f, 1f, 1000f);
                Total = r.Int("maxwelders", 6, 1, 20);
                Force = r.Float("force", 90f, 0f, 600f);
                LastResort = r.Float("lastresort", 15f, 0f, 300f);
                MaxWait = r.Float("maxwait", 120f, 0f, 1800f);
                CalmBallast = r.Bool("calmballast", true);
                Buoyancy = r.Float("buoyancyrisk", 300f, 0f, 3600f);
            }
        }
    }
}
