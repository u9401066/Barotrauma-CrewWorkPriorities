using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Our station's own damage assessment (2.20.6), next to the sub's and never mixed into it: while the station is home
    /// (joined), its known breaches (<see cref="ShipFacts.IsLeakAt"/>), its flooded rooms and its fires (<see cref="FireFighting.ActiveAt"/>).
    /// No stale-air count: one dispenser feeds a whole station, low air there is normal, and it belongs to the air data and
    /// the machine upkeep. Damage control's Active, Level, Flooding, clocks and rings stay the sub's: a station room never
    /// raises them (<see cref="HomeScope.CountsForCrisis"/>). Only rooms with people in or next to them make station
    /// trouble life-critical (<see cref="StationLevel"/>), and only the people in the station are told to suit up. Read by
    /// the station's dispatch (doors, the gates on vanilla's repairs, leaks and fires), the away alert and the departure.
    /// </summary>
    internal static partial class DamageControl
    {
        private static List<Gap> stationBreaches => Mine.stationBreaches;
        /// <summary>Station rooms in trouble (water, a known breach, a known fire), and whether people are in or next to each.</summary>
        private static Dictionary<Hull, bool> stationTrouble => Mine.stationTrouble;
        private static ref int stationWasLevel => ref Mine.stationWasLevel;
        /// <summary>When the station's raw level last reached the level shown (a drop is shown only after <see cref="StationLevelHold"/> s).</summary>
        private static ref double stationLevelAt => ref Mine.stationLevelAt;
        /// <summary>A lower station level is taken this long after the higher one was last seen (a dweller walking in and out of a wet room).</summary>
        internal const double StationLevelHold = 10.0;

        /// <summary>Station rooms more than half under water (as the crew last saw them).</summary>
        internal static int StationFlooded { get => Mine.StationFlooded; private set => Mine.StationFlooded = value; }
        /// <summary>Known breaches of our station while it is home.</summary>
        internal static IReadOnlyList<Gap> StationBreaches => stationBreaches;
        /// <summary>0: nothing; 1: trouble in empty rooms only (ordinary work); 2: trouble where people are (life-critical).</summary>
        internal static int StationLevelNow { get => Mine.StationLevelNow; private set => Mine.StationLevelNow = value; }
        /// <summary>Water coming into a station room people are in: they (only they) suit up.</summary>
        internal static bool StationSuitUp { get => Mine.StationSuitUp; private set => Mine.StationSuitUp = value; }
        /// <summary>Water to deal with in the station: a flooded room or a known breach (the doors are closed against it).</summary>
        internal static bool StationWet => StationFlooded > 0 || stationBreaches.Count > 0;

        /// <summary>This person should be in a diving suit: the sub's call, or water where people are in the station and it is there.</summary>
        internal static bool SuitUpAt(Character c) => SuitUp || (StationSuitUp && HomeScope.InStation(c));

        /// <summary>A station room in trouble with people in or next to it (its work is life-critical).</summary>
        internal static bool StationCritical(Hull hull) => hull != null && stationTrouble.TryGetValue(hull, out bool people) && people;

        /// <summary>A station breach into a room with people in or next to it.</summary>
        internal static bool StationCritical(Gap gap) => gap != null && gap.linkedTo.OfType<Hull>().Any(StationCritical);

        /// <summary>
        /// A broken device in the station is life support for its people: an oxygen generator or a pump while someone is in a
        /// station room (a pump only for a room in trouble). Everything else there is ordinary work, after the sub's.
        /// </summary>
        internal static bool StationLifeSupport(Item item)
        {
            if (item?.Submarine == null || item.Submarine != HomeScope.Station || !HomeScope.IsHome(item.Submarine)) { return false; }
            if (item.GetComponent<OxygenGenerator>() != null) { return Awareness.AirRooms.Any(h => h.Submarine == item.Submarine && Awareness.Occupied(h)); }
            return item.GetComponent<Pump>() != null && StationCritical(item.CurrentHull);
        }

        /// <summary>
        /// A station room is in trouble (checked by cwp:selftest): more than half under water, a known breach with water
        /// pooling behind it, or a known fire. Its air doesn't count (no stale-air count in the station).
        /// </summary>
        internal static bool StationRoomTrouble(float water, bool knownBreach, bool knownFire) =>
            water > FloodedWater || (knownBreach && water >= LeakWater) || knownFire;

        /// <summary>The station's level from its rooms in trouble (checked by cwp:selftest): any with people → 2, only empty ones → 1, none → 0.</summary>
        internal static int StationLevel(int occupiedTrouble, int emptyTrouble) => occupiedTrouble > 0 ? 2 : emptyTrouble > 0 ? 1 : 0;

        /// <summary>
        /// The level shown (checked by cwp:selftest): a rise at once; a drop only once the higher level hasn't been seen for
        /// <paramref name="hold"/> s, so people stepping in and out of a room in trouble don't flip it every second.
        /// </summary>
        internal static int HeldLevel(int raw, int shown, double sinceShownSeen, double hold) => raw >= shown || sinceShownSeen >= hold ? raw : shown;

        private static void ResetStation()
        {
            stationBreaches.Clear();
            stationTrouble.Clear();
            StationFlooded = StationLevelNow = stationWasLevel = 0;
            stationLevelAt = 0;
            StationSuitUp = false;
        }

        /// <summary>Once a second from <see cref="Refresh"/>, after the sub's own state: the station's, while it is home.</summary>
        private static void RefreshStation()
        {
            stationBreaches.Clear();
            stationTrouble.Clear();
            StationFlooded = 0;
            StationSuitUp = false;
            int occupied = 0, empty = 0;
            var station = HomeScope.Station;
            if (station != null && HomeScope.IsHome(station))
            {
                foreach (var gap in Gap.GapList)
                {
                    if (!gap.IsRoomToRoom && gap.Submarine == station && ShipFacts.IsLeakAt(gap, HomePlace.Station) && Awareness.Known(Awareness.Kind.Breach, gap)) { stationBreaches.Add(gap); }
                }
                foreach (var hull in Hull.HullList)
                {
                    if (hull.Removed || hull.Submarine != station || hull.IsWetRoom || HomeScope.IsPen(hull)) { continue; }
                    float water = Awareness.Water(hull);
                    if (water > FloodedWater) { StationFlooded++; }
                    bool breach = stationBreaches.Any(g => g.linkedTo.Contains(hull));
                    bool fire = hull.FireSources.Count > 0 && Awareness.Known(Awareness.Kind.Fire, hull);
                    if (!StationRoomTrouble(water, breach, fire)) { continue; }
                    bool people = HomeScope.CountsForCrisis(HomePlace.Station, Awareness.Occupied(hull) || Awareness.NextToOccupied(hull), HomePlace.Station);
                    stationTrouble[hull] = people;
                    if (!people) { empty++; continue; }
                    occupied++;
                    if (water >= LeakWater && Awareness.Occupied(hull)) { StationSuitUp = true; }
                }
            }
            double now = GameClock.Now;
            int raw = StationLevel(occupied, empty);
            StationLevelNow = HeldLevel(raw, stationWasLevel, now - stationLevelAt, StationLevelHold);
            if (raw >= StationLevelNow) { stationLevelAt = now; }
            if (StationLevelNow != stationWasLevel && Config.IsAuthority) { ReportStation(); }
            stationWasLevel = StationLevelNow;
        }

        /// <summary>The station's state changed: the console, and the call to the people in it when water reaches them.</summary>
        private static void ReportStation()
        {
            if (StationLevelNow == 0)
            {
                Log.Line("[CWP 損管] 哨站：沒有已知的破洞、淹水或火了", Color.LightGreen);
                return;
            }
            string rooms = string.Join("、", stationTrouble.Keys.Take(4).Select(Storage.HullName));
            Log.Line($"[CWP 損管] 哨站：{rooms}（破洞 {stationBreaches.Count}、淹水過半 {StationFlooded} 間）" +
                (StationLevelNow == 2 ? "→ 有人在的房間，算救命的工作" : "→ 沒有人在，算一般工作（船上的先）") + "｜船的損管不受影響", StationLevelNow == 2 ? Color.Orange : Color.LightBlue);
            if (!StationSuitUp) { return; }
            var speaker = Speech.Anyone(c => HomeScope.InStation(c), HomeScope.Available);
            Speech.Say(speaker, Talk.Alert, Topic.Damage, $"哨站{rooms}在進水！在哨站的人先穿潛水衣。", "cwpstationflood", "stationflood", Speech.LifeWarning, 120f, crew: true);
        }

        /// <summary>cwp_status: the station's assessment (only with an own station).</summary>
        internal static string StationSummary() =>
            HomeScope.Station == null ? "" : !HomeScope.IsHome(HomeScope.Station) ? "哨站損管：哨站不在家（沒接上或 enabled=false）"
            : $"哨站損管：{(StationLevelNow == 2 ? "有人的房間有狀況" : StationLevelNow == 1 ? "沒人的房間有狀況" : "沒事")}｜破洞 {stationBreaches.Count}、淹水過半 {StationFlooded} 間、" +
              $"{(FireFighting.ActiveAt(HomePlace.Station) ? "起火" : "沒有火")}{(StationSuitUp ? "｜在站裡的人穿潛水衣" : "")}";
    }
}
