using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The air at home (2.20.6, data only; moved from 2.20.5's outpost air watch): once a second, for every room of home's
    /// life tier (<see cref="HomeScope.IsLifeHome"/>: the sub, our station while it counts), who is in it (crew, and the
    /// station's dwellers, who count as people for the air but never as hands) and whether the air is failing where people
    /// are. These are the real levels, whatever the crew has seen: what to do about it (the radio line, the swap) belongs
    /// to the layers above (the station's machine upkeep reads it).
    /// </summary>
    internal static partial class Awareness
    {
        /// <summary>
        /// Dwellers count as people for the air, unless &lt;Passengers dwellers="none"&gt; (Medical) leaves them out. Set in
        /// App/Wiring.cs.
        /// </summary>
        internal static Func<bool> CountDwellers = () => true;

        private static readonly Dictionary<Hull, (int Crew, int Dwellers)> airPeople = new Dictionary<Hull, (int, int)>();
        private static readonly List<Hull> airRooms = new List<Hull>();

        /// <summary>The rooms of home's life tier whose air counts (<see cref="AirRoom"/>) as of the last refresh.</summary>
        internal static IReadOnlyList<Hull> AirRooms => airRooms;

        private static void ResetAir()
        {
            airPeople.Clear();
            airRooms.Clear();
        }

        /// <summary>
        /// A room counts for the air: people in it or next door, and its oxygen below <paramref name="limit"/>. Checked by
        /// cwp:selftest.
        /// </summary>
        internal static bool AirFailing(float oxygen, bool occupied, bool nextToOccupied, float limit) =>
            (occupied || nextToOccupied) && oxygen < limit;

        /// <summary>
        /// A room whose air counts for people (checked by cwp:selftest): not a wet room (flooded by design) and not a pen of our
        /// station (Home &amp; Harbor's livestock, often under water): their low oxygen would make the station's air "failing"
        /// for good, and the swap life-critical, whenever someone walks next to one. Who stands in one still counts as people.
        /// </summary>
        internal static bool AirRoom(bool wetRoom, bool pen) => !wetRoom && !pen;

        /// <summary>Once a second from <see cref="WorldState.Refresh"/>: home's rooms and who breathes in each.</summary>
        internal static void RefreshAir()
        {
            ResetAir();
            if (Submarine.MainSub == null) { return; }
            foreach (var hull in Hull.HullList)
            {
                if (!hull.Removed && HomeScope.IsLifeHome(hull.Submarine) && AirRoom(hull.IsWetRoom, HomeScope.IsPen(hull))) { airRooms.Add(hull); }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !c.IsHuman || !c.NeedsAir) { continue; }
                bool crewMember = c.IsOnPlayerTeam;
                if (!crewMember && !HomeScope.IsDweller(c)) { continue; }
                var hull = HomeScope.RoomOf(c);
                if (hull == null || !HomeScope.IsLifeHome(hull.Submarine)) { continue; }
                airPeople.TryGetValue(hull, out var n);
                airPeople[hull] = crewMember ? (n.Crew + 1, n.Dwellers) : (n.Crew, n.Dwellers + 1);
            }
        }

        /// <summary>Crew members (bots and players, conscious or not) breathing in the room.</summary>
        internal static int CrewIn(Hull hull) => hull != null && airPeople.TryGetValue(hull, out var n) ? n.Crew : 0;

        /// <summary>People breathing in the room: the crew, and the dwellers unless they are left out (<see cref="CountDwellers"/>).</summary>
        internal static int PeopleIn(Hull hull) =>
            hull != null && airPeople.TryGetValue(hull, out var n) ? n.Crew + (CountDwellers() ? n.Dwellers : 0) : 0;

        /// <summary>Someone breathes in the room.</summary>
        internal static bool Occupied(Hull hull) => PeopleIn(hull) > 0;

        /// <summary>Nobody in the room, but someone in a room next to it (its air is theirs soon).</summary>
        internal static bool NextToOccupied(Hull hull) =>
            hull != null && !Occupied(hull) && hull.GetConnectedHulls(includingThis: false, searchDepth: 1).Any(Occupied);

        /// <summary>A room is failing for the air (<see cref="AirFailing(float, bool, bool, float)"/>) right now.</summary>
        internal static bool AirFailing(Hull hull, float limit) =>
            hull != null && AirRoom(hull.IsWetRoom, HomeScope.IsPen(hull)) && hull.OxygenPercentage < limit && AirFailing(hull.OxygenPercentage, Occupied(hull), NextToOccupied(hull), limit);

        /// <summary>Some room of that home place is failing for the air.</summary>
        internal static bool AirFailing(HomePlace place, float limit) =>
            airRooms.Any(h => HomeScope.PlaceOf(h.Submarine) == place && AirFailing(h, limit));

        /// <summary>cwp_status: the room with people and the least air in each place, as "船：X 45%（2 人）".</summary>
        internal static string AirSummary()
        {
            var parts = new List<string>();
            foreach (var place in new[] { HomePlace.Sub, HomePlace.Station })
            {
                var worst = airRooms.Where(h => HomeScope.PlaceOf(h.Submarine) == place && Occupied(h)).OrderBy(h => h.OxygenPercentage).FirstOrDefault();
                if (worst != null) { parts.Add($"{(place == HomePlace.Sub ? "船" : "哨站")}：{worst.DisplayName?.Value} {worst.OxygenPercentage:0}%（{PeopleIn(worst)} 人）"); }
            }
            return $"家裡的空氣（有人的房間最低）：{(parts.Count > 0 ? string.Join("｜", parts) : "沒有人在家")}";
        }
    }
}
