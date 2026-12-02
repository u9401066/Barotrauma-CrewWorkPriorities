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

            public static void Load(SectionReader r)
            {
                WatchFollow = r.Bool("watch", true);
                Leave = r.Bool("leave", true);
                FollowTrail = r.Bool("trail", true);
                Unsnag = r.Bool("unsnag", true);
            }
        }
    }
}
