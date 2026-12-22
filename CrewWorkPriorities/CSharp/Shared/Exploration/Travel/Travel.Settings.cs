using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The settings for sites.</summary>
    internal static partial class Travel
    {
        /// <summary>&lt;Sites&gt;: getting around in wrecks, ruins, beacon stations and hostile outposts.</summary>
        internal static class Settings
        {
            /// <summary>Out of a site before going anywhere outside it.</summary>
            public static bool Leave = true;
            /// <summary>In a site, along the way the one being followed went when vanilla has no path or is held up.</summary>
            public static bool FollowTrail = true;
            /// <summary>Around an edge a swimming bot is held up at.</summary>
            public static bool Unsnag = true;
            /// <summary>The stuck detection also watches bots following someone there.</summary>
            public static bool WatchFollow = true;
            /// <summary>A bot idle this long (seconds) in a room of a site, with no order or job there, comes aboard (0 = never).</summary>
            public static float SiteIdle = 9f;
            /// <summary>
            /// Following from the water into a site: CWP keeps steering while vanilla has no way (looking for one every few
            /// seconds), instead of 12 s turns with 4 s back to a vanilla go-to that has none.
            /// </summary>
            public static bool HoldSteer = true;
            /// <summary>A closed door of the site on the way in is opened from outside (its outer button, or the door's own).</summary>
            public static bool OutsideDoors = true;
            /// <summary>2.23.1: a site's groups of waypoints joined to nothing are joined to the rest (for the round only; RouteMend).</summary>
            public static bool Mend = true;
            /// <summary>
            /// 2.23.1: where that can't be done: a bot with no path leaves such a group out of its searches, takes the leader's
            /// ladder or drop, and says why once, trying again less and less often.
            /// </summary>
            public static bool OffIsland = true;

            /// <summary>Reads &lt;Sites&gt;.</summary>
            public static void Load(SectionReader r)
            {
                WatchFollow = r.Bool("watch", true);
                Leave = r.Bool("leave", true);
                FollowTrail = r.Bool("trail", true);
                Unsnag = r.Bool("unsnag", true);
                SiteIdle = r.Float("siteidle", 9f, 0f, 600f);
                HoldSteer = r.Bool("holdsteer", true);
                OutsideDoors = r.Bool("outsidedoors", true);
                Mend = r.Bool("mend", true);
                OffIsland = r.Bool("offisland", true);
            }
        }
    }
}
