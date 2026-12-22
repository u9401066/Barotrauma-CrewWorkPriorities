using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The self-rescue settings.</summary>
    internal static partial class SelfRescue
    {
        /// <summary>&lt;SelfRescue&gt;: stuck bots reroute, cut blocking doors (or the hull from outside), or radio for help.</summary>
        internal static class Settings
        {
            public static bool Enabled = true;
            public static bool CutDoors = true;
            public static bool CutWalls = true;
            /// <summary>Inside the sub: cut a door only after this many stuck events at the same spot.</summary>
            public static int BreachAfter = 3;
            public static float BlockSeconds = 90f;
            /// <summary>Something lying in the way (a crate, an ammo box, a diving suit): the stuck bot carries it off.</summary>
            public static bool ClearItems = true;
            /// <summary>Last resort for a spot that keeps catching bots: put the bot on the next path node when it's close and no wall is between.</summary>
            public static bool Nudge = true;
            /// <summary>2.23.1: stretches of our own sub that keep catching bots are remembered over rounds and cost more; cwp_route blocks and links them.</summary>
            public static bool Routes = true;

            public static void Load(SectionReader r)
            {
                Enabled = r.Bool("enabled", true);
                CutDoors = r.Bool("cutdoors", true);
                CutWalls = r.Bool("cutwalls", true);
                BreachAfter = r.Int("breachafter", 3, 2, 10);
                BlockSeconds = r.Float("blockseconds", 90f, 0f, 600f);
                ClearItems = r.Bool("clearitems", true);
                Nudge = r.Bool("nudge", true);
                Routes = r.Bool("routes", true);
            }
        }
    }
}
