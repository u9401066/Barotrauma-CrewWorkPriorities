// 2.22.7 (K4, SPEC-2.22.7 §3.10, H1): the vent pests' tag moved into Home & Harbor's adapter (HomeFacts.IsPest); no mod name here.
using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Hostiles at home (2.20.6). Home &amp; Harbor keeps creatures in the station (pets, pen stock, the creatures it saves
    /// with the outpost), none of them on the crew's team, so vanilla's "hostile" alone would keep the crew in a boarding
    /// alert for as long as it is docked. <see cref="HostileHere(Character)"/> is the one question every place asks where
    /// hostility meets home (intruders, threats, turrets, the outside watches, escorts): on the sub, or anywhere but our
    /// station, it is the old <see cref="WorldState.IsHostile"/>; in a room of our station only someone who attacked a crew
    /// member or a dweller lately, a hostile human who isn't kept in a pen, or a vent pest. Station intruders set the
    /// crew's boarding alert only while the station is home (<see cref="SetsBoarded"/>); otherwise they are the station's
    /// own (<see cref="StationIntruders"/>), for the bots in it. Dwellers (the station's own people) are told apart here too.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>Someone who hit a crew member or a dweller counts as hostile in the station for this long (s), penned or not.</summary>
        private const double AttackMemory = 30.0;
        private static Dictionary<Character, double> attackedAt => Mine.attackedAt;
        private static List<Character> stationIntruders => Mine.stationIntruders;
        /// <summary>
        /// 2.23.0 (&lt;HomeFixes stationdefence&gt;): creatures seen out of every room for <see cref="WildAfter"/> looks in a row
        /// this round, and the looks so far: one of them inside the station came in from the water, so it is no creature the
        /// station keeps (Home &amp; Harbor saves whatever creature is in it when the round ends, Ref R221). Before, a crawler that broke in was nobody's enemy until it had bitten someone.
        /// </summary>
        private static Dictionary<Character, int> outsideLooks => Mine.outsideLooks;
        /// <summary>Looks (seconds) out of every room before a creature counts as from the water (one just spawned or loaded has no room yet) (APPROX A-23.24).</summary>
        private const int WildAfter = 3;
        /// <summary>No creature is counted this long after the round starts (the station's saved ones are being placed).</summary>
        private const double WildGrace = 15.0;

        /// <summary>
        /// Known hostiles in our station while it is not home (undocked, or &lt;Home enabled="false"&gt;) but counts for life
        /// support: the station's own trouble, read by the bots in it, never the sub's boarding alert. Filled by
        /// <see cref="WorldState.Refresh"/>.
        /// </summary>
        internal static IReadOnlyList<Character> StationIntruders => stationIntruders;

        /// <summary>
        /// Station patients are under the crew's medical rules (2.20.6): a crew member down or hurt in our station while it
        /// is home is a patient event like one aboard, and the rescue, the rounds and the medic's report take them, the sub's
        /// first for ordinary care (<see cref="HomeWork.Rescue"/>).
        /// </summary>
        internal static bool StationPatients => true;

        /// <summary>
        /// The one hostility rule at home, on plain values (checked by cwp:selftest): outside our station's rooms whatever
        /// vanilla's hostility says (true here: the caller asked it first); in them, someone who attacked a crew member or
        /// a dweller in the last <see cref="AttackMemory"/> s (even from a pen: a starving pen creature that bites counts),
        /// a human who is neither a pet nor penned, a vent pest, or (2.23.0, <paramref name="cameIn"/>) a creature that came in
        /// from the water and isn't penned. A pet, penned stock and the creatures Home &amp; Harbor keeps in the station are no
        /// intruders.
        /// </summary>
        internal static bool HostileHere(bool isHuman, bool isPet, bool penned, bool ventPest, bool attackedRecently, bool inStationHull, bool cameIn = false) =>
            !inStationHull || attackedRecently || (isHuman && !isPet && !penned) || ventPest || (cameIn && !isPet && !penned);

        /// <summary>
        /// <see cref="WorldState.IsHostile"/>, and in a room of our station (joined or not) also <see cref="HostileHere(bool, bool, bool, bool, bool, bool, bool)"/>.
        /// Without a station it is exactly the old rule. Every caller outside the home scope asks this (lint R8).
        /// </summary>
        internal static bool HostileHere(Character c)
        {
            if (!WorldState.IsHostile(c)) { return false; }
            var room = RoomOf(c);
            if (Station == null || room == null || room.Submarine != Station) { return true; }
            return HostileHere(c.IsHuman, c.IsPet, IsPen(room), IsVentPest(c), AttackedRecently(c), true, CameIn(c));
        }

        /// <summary>
        /// Where station intruders go (checked by cwp:selftest): on the sub they board the sub; in the station they set the
        /// crew's boarding alert only while the station is home (joined, &lt;Home enabled&gt;: one walk from the sub), else they
        /// stay the station's (<see cref="StationIntruders"/>). Away they are nobody's intruders.
        /// </summary>
        internal static bool SetsBoarded(HomePlace place, bool stationIsHome) =>
            place == HomePlace.Sub || (place == HomePlace.Station && stationIsHome);

        /// <summary>In a room of our own station (joined or not).</summary>
        internal static bool InStation(Character c) => c != null && Station != null && RoomOf(c)?.Submarine == Station;

        /// <summary>
        /// One of the station's own people. Escort passengers and rescued hostages remain guests after entering the station.
        /// Never a managed bot (they are not on the crew's team) and never a pair of hands; people for the air and eyes.
        /// </summary>
        internal static bool IsDweller(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsHuman && c.TeamID == CharacterTeamType.FriendlyNPC && Station != null &&
            (RoomOf(c)?.Submarine ?? c.Submarine) == Station && !c.IsEscorted && !Hostage(c);

        /// <summary>Vanilla does not mark rescued hostages as escorted. Use the rescue roster, never unrevealed allegiances.</summary>
        internal static bool Hostage(Character c)
        {
            if (c == null || GameMain.GameSession?.Missions is not { } missions) { return false; }
            foreach (var mission in missions)
            {
                if (mission is AbandonedOutpostMission outpost && outpost.requireRescue.Contains(c)) { return true; }
            }
            return false;
        }

        /// <summary>The room someone is in (the ragdoll's when the character is disabled far from every client).</summary>
        internal static Hull RoomOf(Character c) => c == null ? null : Hull(c);

        /// <summary>Hit a crew member or a dweller within <see cref="AttackMemory"/> s (as of the last refresh).</summary>
        internal static bool AttackedRecently(Character c) => attackedAt.TryGetValue(c, out double at) && GameClock.Now - at < AttackMemory;

        /// <summary>2.26.2: when each creature or human last broke a wall of home open (<see cref="NoteBroke"/>).</summary>
        private static Dictionary<Character, double> brokeAt => Mine.brokeAt;

        /// <summary>2.26.2: a blow of <paramref name="who"/> has just opened a wall of home (Senses' hull hit: a new outer gap).</summary>
        internal static void NoteBroke(Character who)
        {
            if (who == null) { return; }
            if (brokeAt.Count > 32) { foreach (var gone in brokeAt.Keys.Where(c => c.Removed || c.IsDead).ToList()) { brokeAt.Remove(gone); } }
            brokeAt[who] = GameClock.Now;
        }

        /// <summary>2.26.2: when <paramref name="who"/> last broke a wall of home (negative infinity: never, or longer ago than <see cref="AttackMemory"/>).</summary>
        internal static double BrokeAt(Character who) =>
            who != null && brokeAt.TryGetValue(who, out double at) && GameClock.Now - at < AttackMemory ? at : double.NegativeInfinity;

        /// <summary>
        /// 2.26.2 (&lt;HomeFixes stationdefence&gt;): docked at our own station, a creature out in the water is nobody's business while
        /// the station's alarm is quiet: it calls no fight, takes nobody to a gun and holds no work up. One that breaks a wall or
        /// comes in raises the alarm (StationDefence) and is no longer ignored. At sea and at any other dock: false.
        /// </summary>
        internal static bool IgnoredOutside(Character c) =>
            Fixes.HomeStationDefence.On && c != null && !c.IsHuman && Station != null && IsHome(Station) && !StationAlarm.On && c.Submarine == null && RoomOf(c) == null;

        /// <summary>2.23.0: the creature was out in the water this round (<see cref="TrackWild"/>); never with &lt;HomeFixes stationdefence&gt; off.</summary>
        private static bool CameIn(Character c) => Fixes.HomeStationDefence.On && outsideLooks.TryGetValue(c, out int looks) && looks >= WildAfter;

        /// <summary>2.23.0: once a second while there is a station: which creatures are out in the water (counted up to <see cref="WildAfter"/>, then kept).</summary>
        private static void TrackWild(double now)
        {
            if (Station == null || !Fixes.HomeStationDefence.On)
            {
                if (outsideLooks.Count > 0) { outsideLooks.Clear(); }
                return;
            }
            // R20 hold: no creature is counted in the round's first seconds
            if (now - WorldState.RoundStart < WildGrace) { return; }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.IsHuman || c.IsPet) { continue; }
                outsideLooks.TryGetValue(c, out int looks);
                if (looks >= WildAfter) { continue; }
                if (c.Submarine == null && RoomOf(c) == null) { outsideLooks[c] = looks + 1; }
                else if (looks > 0) { outsideLooks.Remove(c); }
            }
            if (outsideLooks.Count > 64) { foreach (var gone in outsideLooks.Keys.Where(c => c.Removed || c.IsDead).ToList()) { outsideLooks.Remove(gone); } }
        }

        /// <summary>
        /// A station vent pest, by the pest tags another mod declared (Home &amp; Harbor's adapter, <see cref="HomeFacts.IsPest"/>,
        /// cached per prefab there); none declared: nobody is.
        /// </summary>
        private static bool IsVentPest(Character c) => HomeFacts.IsPest(c);

        /// <summary>
        /// Once a second while there is a station: who has been hurting the crew or the dwellers. Vanilla keeps each
        /// victim's last attackers with damage that fades by about a point a second, so a bite is still there at the
        /// next look; seen with damage left, the attacker's time is renewed.
        /// </summary>
        private static void TrackAttacks(double now)
        {
            if (Station == null)
            {
                if (attackedAt.Count > 0) { attackedAt.Clear(); }
                return;
            }
            foreach (var victim in Character.CharacterList)
            {
                if (victim.Removed || victim.IsDead || !victim.IsHuman || (!victim.OnOurTeam() && !IsDweller(victim))) { continue; }
                foreach (var attacker in victim.LastAttackers)
                {
                    if (attacker?.Character is Character who && who != victim && attacker.Damage > 0f) { attackedAt[who] = now; }
                }
            }
            if (attackedAt.Count > 32)
            {
                foreach (var gone in attackedAt.Where(p => p.Key.Removed || p.Key.IsDead || now - p.Value >= AttackMemory).Select(p => p.Key).ToList()) { attackedAt.Remove(gone); }
            }
        }

        /// <summary>The station's known intruders this second (see <see cref="StationIntruders"/>); set by <see cref="WorldState.Refresh"/>.</summary>
        internal static void SetStationIntruders(IEnumerable<Character> intruders)
        {
            stationIntruders.Clear();
            stationIntruders.AddRange(intruders);
        }
    }
}
