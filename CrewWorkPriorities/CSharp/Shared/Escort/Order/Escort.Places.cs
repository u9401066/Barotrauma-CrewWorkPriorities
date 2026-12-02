using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Where the one escorted is: aboard, at a way out, away.</summary>
    internal static partial class Escort
    {
        /// <summary>In the water, or in a sub that isn't ours: a wreck, ruin, beacon, enemy or mission sub (a friendly outpost only with outposts="true").</summary>
        internal static bool IsAway(Character c)
        {
            if (c == null) { return false; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            var sub = c.Submarine;
            if (hull == null || sub == null) { return true; }
            if (WorldState.IsCrewSub(sub)) { return false; }
            if (sub.Info?.IsOutpost == true && Level.IsLoadedFriendlyOutpost && !Settings.Outposts) { return false; }
            return true;
        }

        /// <summary>
        /// A way out of the sub, whatever the design: a room named an airlock (inner and outer door), one with a door or
        /// hatch to the sea (top hatch, side hatch, an undocked docking port), or a permanent opening with no door at all
        /// (a moonpool, an open shaft).
        /// </summary>
        internal static bool IsExit(Hull hull) => hull != null && (IsAirlockRoom(hull) || HasSeaDoor(hull) || HasSeaOpening(hull));

        /// <summary>
        /// The charge is on the way out: in an airlock, or suited up next to a door or opening to the sea. A hatch room
        /// that is just a corridor (top hatch, docking hatch) doesn't count when walked through in normal clothes.
        /// </summary>
        internal static bool IsDeparture(Hull hull, bool suited) => hull != null && (IsAirlockRoom(hull) || (suited && (HasSeaDoor(hull) || HasSeaOpening(hull))));

        // Hull.IsAirlock can't be trusted (vanilla sets it for every hull once any airlock-tagged item exists elsewhere).
        private static bool IsAirlockRoom(Hull hull) => hull.RoomName != null && hull.RoomName.Contains("airlock", StringComparison.OrdinalIgnoreCase);

        private static bool HasSeaDoor(Hull hull) => hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor != null);

        /// <summary>A gap to the sea placed in the editor (not a hole in a wall), big enough to swim through and open.</summary>
        private static bool HasSeaOpening(Hull hull) =>
            hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor == null && g.ConnectedWall == null && g.Open > 0.5f && g.Size >= 50f);

        /// <summary>What kind of way out a room is (for the log).</summary>
        internal static string ExitKind(Hull hull) =>
            hull == null ? "?" : IsAirlockRoom(hull) ? "氣閘" : HasSeaDoor(hull) ? "通海的門/艙口" : HasSeaOpening(hull) ? "通海的開口（月池）" : "不是出口";
    }
}
