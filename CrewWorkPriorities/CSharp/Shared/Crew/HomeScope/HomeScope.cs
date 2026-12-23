using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Where something belongs at home: the sub, our own station, or neither (always written qualified: a bare Station is <see cref="HomeScope.Station"/>).</summary>
    internal enum HomePlace { Away, Sub, Station }

    /// <summary>
    /// Why something is taken from the other home place (<see cref="HomeScope.MayDraw"/>): Normal never crosses; Critical
    /// (air for an occupied room, ammo while boarded, sealing a breach into an occupied room) above the reserve; Rescue (a
    /// suffocating person, a waiting patient) even from the reserve; Restock (2.20.7: the station's spares below its reserve,
    /// moved over from the sub's surplus for good) only above the source's reserve. Not "Need": several classes nest a type
    /// of that name.
    /// </summary>
    internal enum DrawNeed { Normal, Critical, Rescue, Restock }

    /// <summary>
    /// 家園範圍 (2.20.6, the home scope). Docked at the crew's own Home &amp; Harbor station, crew and station are one
    /// community: the sub and the station are both "home", with the sub first for ordinary work and the station helped
    /// because it is short-handed, under the same CWP settings (no second rule set). Two tiers answer "where do we look
    /// after things": the general tier (<see cref="IsHome"/>) is the crew sub, plus our own station while it is joined to
    /// the main sub (the bots there pass <see cref="WorldState.IsAvailable"/>, so the walk is implied); the life tier
    /// (<see cref="IsLifeHome"/>, <see cref="Available"/>) also keeps the station while crew are in it, docked or not, for
    /// air and machine upkeep only. What sails is still <see cref="WorldState.IsCrewSub"/>; what each place owns is the
    /// item's origin (HomeScope.Origin.cs), and the order between places is <see cref="Rank"/> and <see cref="MayStaff"/>
    /// (HomeScope.Rules.cs). <see cref="Refresh"/> runs from <see cref="WorldState.Refresh"/> once a second. Without the DLC
    /// there is no own station: every answer here is then the crew sub's, as before.
    /// </summary>
    internal static partial class HomeScope
    {
        internal static Module Register() => new Module("家園範圍")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Home", Settings.Load) }
        };

        /// <summary>Looking for our station this often while none is loaded (a pass over the loaded subs only).</summary>
        private const double FindInterval = 5.0;
        /// <summary>Origin records of items that are gone are dropped this often.</summary>
        private const double PruneInterval = 60.0;
        private static ref double nextFind => ref Mine.nextFind;
        private static ref double nextPrune => ref Mine.nextPrune;
        /// <summary>When a crew member was last seen in the station (NegativeInfinity: not this round), for the linger.</summary>
        private static ref double crewSeen => ref Mine.crewSeen;
        private static ref bool wasJoined => ref Mine.wasJoined;

        /// <summary>
        /// Our own station this round (<see cref="WorldState.IsOwnOutpost"/>), whether or not it counts right now; null
        /// without one. The predicates ask <see cref="Joined"/> or <see cref="StationLife"/> as well.
        /// </summary>
        internal static Submarine Station { get => Mine.Station; private set => Mine.Station = value; }
        /// <summary>The station is connected to the main sub (docked, directly or through another of our subs): the general tier.</summary>
        internal static bool Joined { get => Mine.Joined; private set => Mine.Joined = value; }
        /// <summary>The station counts for life support: joined, crew inside, or crew left less than <see cref="Settings.Linger"/> s ago.</summary>
        internal static bool StationLife { get => Mine.StationLife; private set => Mine.StationLife = value; }
        /// <summary>A crew member (a player-team human, conscious or not) is in one of the station's rooms now.</summary>
        internal static bool CrewInStation { get => Mine.CrewInStation; private set => Mine.CrewInStation = value; }

        /// <summary>
        /// The sub can't spare anyone for the station's ordinary work: a crisis, intruders aboard, a fire aboard, a departure
        /// recall (<see cref="NeedsHands"/>). Set in App/Wiring.cs.
        /// </summary>
        internal static Func<bool> SubNeedsHands = () => false;
        /// <summary>A departure recall is on: station work stops, the crew goes aboard. Set by the departure's recall (Logistics).</summary>
        internal static bool Recall { get => Mine.Recall; set => Mine.Recall = value; }

        /// <summary>
        /// 2.21.0 g5: the sub is about to leave, so nothing new crosses the dock to be refilled (a tank taken across now would
        /// sail away): the departure recall itself (<see cref="Recall"/>, a player at the sub's helm for &lt;Home recalldwell&gt;
        /// seconds while joined; a glance at the nav terminal doesn't count).
        /// </summary>
        internal static bool LeavingSoon => Recall;

        public static void Reset()
        {
            Station = null;
            Joined = StationLife = CrewInStation = wasJoined = Recall = false;
            crewSeen = double.NegativeInfinity;
            nextFind = nextPrune = 0;
            origins.Clear();
            unrecordedSaid = undockedThisRound = lentSaid = false;
            EndTagged = false;
            ResetHarbor();
            ResetHostiles();
            ResetStaffing();
        }

        /// <summary>The general tier: the crew sub, or our own station while it is joined (and &lt;Home enabled&gt;).</summary>
        internal static bool IsHome(Submarine s) => s != null && Home(WorldState.IsCrewSub(s), Settings.Enabled, s == Station, Joined);

        /// <summary>The life tier: the crew sub, or our own station while it counts for life support (whatever &lt;Home enabled&gt; says).</summary>
        internal static bool IsLifeHome(Submarine s) => s != null && LifeHome(WorldState.IsCrewSub(s), s == Station, StationLife);

        /// <summary>
        /// Which place a sub is: one of the crew subs, our own station (joined or not), or away. 2.22.10 (§3.6): read from
        /// <see cref="Sides.PlaceOf(Submarine)"/>, the one owner of where a room is (Home → Sub, Station → Station, the rest away).
        /// </summary>
        internal static HomePlace PlaceOf(Submarine s) => Sides.PlaceOf(s) switch
        {
            CrewWorkPriorities.Place.Home => HomePlace.Sub,
            CrewWorkPriorities.Place.Station => HomePlace.Station,
            _ => HomePlace.Away,
        };

        /// <summary>
        /// 2.22.10: the crew-sub and own-station test <see cref="Sides.PlaceOf(Submarine)"/> starts from (lint R3: the own
        /// outpost is asked only in the home scope); everyone else asks Sides.PlaceOf or <see cref="PlaceOf"/>.
        /// </summary>
        internal static HomePlace Classify(Submarine s) => Place(WorldState.IsCrewSub(s), WorldState.IsOwnOutpost(s));

        /// <summary>In a room of home (general tier): what bucket-A callers ask instead of <see cref="WorldState.IsAboard"/>.</summary>
        internal static bool IsAtHome(Character c) => c != null && Hull(c) != null && IsHome(c.Submarine);

        /// <summary>
        /// Life tier only (air, machine upkeep, dragging to air, their speakers): <see cref="WorldState.IsAvailable"/>, or able
        /// and in our station while it counts for life support (the bots left there when the sub is away).
        /// </summary>
        internal static bool Available(Character c) =>
            WorldState.IsAvailable(c) || (WorldState.IsAble(c) && Station != null && c.Submarine == Station && StationLife);

        /// <summary>The room someone is in; the ragdoll's when the character is disabled far from every client.</summary>
        private static Hull Hull(Character c) => c.CurrentHull ?? c.AnimController?.CurrentHull;

        /// <summary>
        /// Who should say a warning about <paramref name="where"/> (the preference in <see cref="Speech.Anyone"/>; life-tier
        /// lines pass <see cref="Available"/> as who may speak at all): a bot at home in that place or one joined to it.
        /// </summary>
        internal static bool SpeaksFor(Character speaker, Submarine where)
        {
            var sub = speaker?.Submarine;
            return Speaks(sub != null && IsLifeHome(sub), sub != null && sub == where, sub != null && where != null && sub.IsConnectedTo(where));
        }

        /// <summary>Once a second from <see cref="WorldState.Refresh"/>: the station, whether it is joined, whether crew are in it.</summary>
        internal static void Refresh(Submarine mainSub, double now)
        {
            if (Station != null && (Station.Removed || !WorldState.IsOwnOutpost(Station))) { Station = null; }
            if (Station == null && now >= nextFind)
            {
                nextFind = now + FindInterval;
                var start = Level.Loaded?.StartOutpost;
                Station = WorldState.IsOwnOutpost(start) ? start : Submarine.Loaded.FirstOrDefault(WorldState.IsOwnOutpost);
                // 2.21.0 g5: the saved origin tags become records now, before the ownership boundary's stamp (it waits for a station).
                if (Station != null) { Safely("RestoreOrigins", RestoreOrigins); }
            }
            var station = Station;
            bool connected = station != null && mainSub != null && station.IsConnectedTo(mainSub);
            bool ownTeam = station != null && mainSub != null && station.TeamID == mainSub.TeamID;
            bool outpost = station?.Info?.IsOutpost == true;
            CrewInStation = station != null && Character.CharacterList.Any(c =>
                c.IsHuman && c.OnOurTeam() && !c.IsDead && !c.Removed && Hull(c)?.Submarine == station);
            if (CrewInStation) { crewSeen = now; }
            Joined = Counts(false, ownTeam, outpost, connected, CrewInStation, now - crewSeen, Settings.Linger);
            StationLife = Counts(true, ownTeam, outpost, connected, CrewInStation, now - crewSeen, Settings.Linger);
            if (Joined != wasJoined && Config.IsAuthority && station != null)
            {
                Log.Line(Joined
                    ? $"[CWP 哨站] 和自家哨站 {StationName(station)} 接上了：船和哨站算同一個家{(Settings.Enabled ? "" : "（<Home enabled=\"false\">：一般工作只照顧船，哨站只有維生）")}"
                    : $"[CWP 哨站] 離開自家哨站 {StationName(station)}：一般工作回到只照顧船{(CrewInStation ? "，留在哨站的人只顧維生" : "")}", Color.LightBlue);
            }
            if (station != null) { bool joined = Joined, was = wasJoined; Safely("TrackDeparture", () => TrackDeparture(joined, was)); }
            wasJoined = Joined;
            TrackAttacks(now);
            TrackWild(now);
            if (now >= nextPrune)
            {
                nextPrune = now + PruneInterval;
                PruneOrigins();
            }
        }

        /// <summary>
        /// Runs a 2.21.0 g5 step inside the once-a-second refresh (called from many modules' updates, not guarded there): a
        /// failure costs its log line, never the rest of the refresh (or the same exception every second).
        /// </summary>
        private static void Safely(string what, System.Action step)
        {
            try { step(); }
            catch (System.Exception e) { ModLog.Error($"HomeScope.{what}", e); }
        }

        /// <summary>The station's name as the map shows it.</summary>
        internal static string StationName(Submarine sub) =>
            sub?.Info?.DisplayName?.Value is string name && name.Length > 0 ? name : sub?.Info?.Name ?? "哨站";

        /// <summary>cwp_status: the station, joined or not, who is in it, the switch.</summary>
        public static string Summary()
        {
            if (Station == null) { return "家園範圍：沒有自家哨站（只照顧船）"; }
            string state = Joined ? "已接上（船和哨站同一個家）" : StationLife ? "沒接上，哨站只顧維生" : "沒接上，也沒有人在哨站";
            string intruders = stationIntruders.Count > 0 ? $"｜哨站自己的入侵者 {stationIntruders.Count}（{string.Join("、", stationIntruders.Take(3).Select(c => c.DisplayName))}）" : "";
            return $"家園範圍：{StationName(Station)}｜{state}｜哨站裡{(CrewInStation ? "有" : "沒有")}船員｜一般工作{(Settings.Enabled ? "含哨站" : "只照顧船（enabled=false）")}｜原處紀錄 {origins.Count} 件{intruders}{StaffingSummary()}";
        }
    }
}
