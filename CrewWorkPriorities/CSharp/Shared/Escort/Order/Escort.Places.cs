using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Where the one escorted is: aboard, at a way out, away.</summary>
    internal static partial class Escort
    {
        /// <summary>
        /// In the water, or in a sub that isn't ours: a wreck, ruin, beacon, enemy or mission sub (a friendly outpost only
        /// with outposts="true"). Our own station is home, never away (2.20.6), whatever outposts says. Our own shuttle or
        /// drone out on a trip is away (the escort goes along with its charge), but no site to send anyone home from
        /// (<see cref="IsOwnVessel"/>).
        /// </summary>
        internal static bool IsAway(Character c)
        {
            if (c == null) { return false; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            return hull == null || c.Submarine == null || AwayIn(c.Submarine, Settings.Outposts);
        }

        /// <summary>
        /// In a room of this sub counts as away (<see cref="IsAway"/> for someone in one of its rooms, with the outposts
        /// setting given; the smoke check reads it).
        /// </summary>
        internal static bool AwayIn(Submarine sub, bool outposts) =>
            Away(sub != null, WorldState.IsCrewSub(sub), HomeScope.PlaceOf(sub) == HomePlace.Station, WorldState.IsFriendlyOutpost(sub), outposts);

        /// <summary>Use the occupied room across a docking seam, as in IsAway. A station visit is not a global change of allegiance.</summary>
        internal static Submarine RoomSub(Character c) => (c?.CurrentHull ?? c?.AnimController?.CurrentHull)?.Submarine;

        internal static bool OrderedStation(bool automatic, bool crewSub, bool ownStation, bool target) =>
            !automatic && !crewSub && !ownStation && target;

        /// <summary>
        /// An explicit escort follows into the active outpost mission's rooms even on a friendly level. Match the first
        /// loaded submarine of the mission's type, just as AbandonedOutpostMission does. Never use its main-sub fallback,
        /// visit another outpost on the same level or read enemy positions. Keep the party together on the way back, too.
        /// </summary>
        internal static Submarine MissionStation(Character charge, bool automatic)
        {
            var sub = RoomSub(charge);
            if (automatic || sub == null || sub.Removed || sub.Info?.Type != SubmarineType.Outpost ||
                GameMain.GameSession?.Missions is not { } missions) { return null; }
            foreach (var mission in missions)
            {
                if (mission is not AbandonedOutpostMission site || site.submarineType != SubmarineType.Outpost) { continue; }
                foreach (var loaded in Submarine.Loaded)
                {
                    if (loaded.Info?.Type != site.submarineType) { continue; }
                    return OrderedStation(automatic, WorldState.IsCrewSub(sub), HomeScope.PlaceOf(sub) == HomePlace.Station,
                        loaded == sub) ? sub : null;
                }
            }
            return null;
        }

        /// <summary>
        /// Our own vessel: a sub on the crew's team that is no outpost, the main sub and its shuttles and drones, docked or
        /// out on a trip (undocked it is no crew sub and counts as a site). Never a site to send anyone home from: vanilla
        /// idles in it (same team) and keeps suits on there, so its riders were sent home and swam off mid-trip (2.20.7).
        /// Wrecks, ruins, beacons and enemy or mission subs are never on the crew's team.
        /// </summary>
        internal static bool IsOwnVessel(Submarine sub)
        {
            var mainSub = Submarine.MainSub;
            return sub != null && mainSub != null && sub.TeamID == mainSub.TeamID && sub.Info?.IsOutpost != true;
        }

        /// <summary>
        /// <see cref="IsAway"/> on plain values (checked by cwp:selftest): out of every room is away; a crew sub and our own
        /// station (docked or not) never; another friendly outpost only with outposts="true"; anything else is.
        /// </summary>
        internal static bool Away(bool inRoom, bool crewSub, bool ownStation, bool friendlyOutpost, bool outposts) =>
            !inRoom || !(crewSub || ownStation || (friendlyOutpost && !outposts));

        /// <summary>
        /// A way out of the sub that somebody can take, whatever the design: a room with a door or hatch to the sea (top hatch, side hatch) that
        /// opens by hand or stands open, or with a permanent opening and no door at all (a moonpool, an open shaft). A room named an airlock with
        /// nothing but a docking port's hatch is none (2.26.1); with no sea door known (docked) its name counts. Whether one bot can take it:
        /// <see cref="AIObjectiveLeaveSub.WayThrough"/>; whether the sea is behind one of its doors, whoever opens it: <see cref="BySea"/>.
        /// </summary>
        internal static bool IsExit(Hull hull) => hull != null && (HasSeaDoor(hull) || HasSeaOpening(hull) || (IsAirlockRoom(hull) && !AtSeaDoor(hull)));

        /// <summary>
        /// A room between the sub and the sea: an airlock by name, one with any door or hatch to the sea (a docking port's too), or an opening. Its
        /// inner doors are kept shut, nothing is put down there, and water in it is no flood.
        /// </summary>
        internal static bool BySea(Hull hull) => hull != null && (IsAirlockRoom(hull) || AtSeaDoor(hull) || HasSeaOpening(hull));

        /// <summary>
        /// The charge is on the way out: in an airlock, or suited up next to a door or opening to the sea. A hatch room
        /// that is just a corridor (top hatch, docking hatch) doesn't count when walked through in normal clothes.
        /// </summary>
        internal static bool IsDeparture(Hull hull, bool suited) => hull != null && (IsAirlockRoom(hull) || (suited && (HasSeaDoor(hull) || HasSeaOpening(hull))));

        // Hull.IsAirlock can't be trusted (vanilla sets it for every hull once any airlock-tagged item exists elsewhere).
        private static bool IsAirlockRoom(Hull hull) => hull.RoomName != null && hull.RoomName.Contains("airlock", StringComparison.OrdinalIgnoreCase);

        /// <summary>A door or hatch to the sea that somebody can open, or that is open (not a docking port's hatch: <see cref="DoorControl.HandWorked"/>).</summary>
        private static bool HasSeaDoor(Hull hull) =>
            hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor is Door door && (door.CanBeTraversed || DoorControl.HandWorked(door)));

        private static bool AtSeaDoor(Hull hull) => hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor != null);

        /// <summary>A gap to the sea placed in the editor (not a hole in a wall), big enough to swim through and open.</summary>
        private static bool HasSeaOpening(Hull hull) =>
            hull.ConnectedGaps.Any(g => !g.IsRoomToRoom && g.ConnectedDoor == null && g.ConnectedWall == null && g.Open > 0.5f && g.Size >= 50f);

        /// <summary>What kind of way out a room is (for the log).</summary>
        internal static string ExitKind(Hull hull) =>
            hull == null ? "?" : IsAirlockRoom(hull) ? "氣閘" : HasSeaDoor(hull) ? "通海的門/艙口" : HasSeaOpening(hull) ? "通海的開口（月池）" : "不是出口";
    }
}
