using Barotrauma;
using System;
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
        /// <summary>The tag Home &amp; Harbor's vent pests carry in their character file (InfestableVentComponent spawns them).</summary>
        private static readonly Identifier PestTag = "outpostpest".ToIdentifier();

        private static readonly Dictionary<Character, double> attackedAt = new Dictionary<Character, double>();
        private static readonly Dictionary<CharacterPrefab, bool> pestPrefabs = new Dictionary<CharacterPrefab, bool>();
        private static readonly List<Character> stationIntruders = new List<Character>();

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

        /// <summary>Round start: no one has attacked anyone, nobody is in the station.</summary>
        private static void ResetHostiles()
        {
            attackedAt.Clear();
            stationIntruders.Clear();
        }

        /// <summary>
        /// The one hostility rule at home, on plain values (checked by cwp:selftest): outside our station's rooms whatever
        /// vanilla's hostility says (true here: the caller asked it first); in them, someone who attacked a crew member or
        /// a dweller in the last <see cref="AttackMemory"/> s (even from a pen: a starving pen creature that bites counts),
        /// a human who is neither a pet nor penned, or a vent pest. A pet, penned stock and the creatures Home &amp; Harbor
        /// keeps in the station are no intruders.
        /// </summary>
        internal static bool HostileHere(bool isHuman, bool isPet, bool penned, bool ventPest, bool attackedRecently, bool inStationHull) =>
            !inStationHull || attackedRecently || (isHuman && !isPet && !penned) || ventPest;

        /// <summary>
        /// <see cref="WorldState.IsHostile"/>, and in a room of our station (joined or not) also <see cref="HostileHere(bool, bool, bool, bool, bool, bool)"/>.
        /// Without a station it is exactly the old rule. Every caller outside the home scope asks this (lint R8).
        /// </summary>
        internal static bool HostileHere(Character c)
        {
            if (!WorldState.IsHostile(c)) { return false; }
            var room = RoomOf(c);
            if (Station == null || room == null || room.Submarine != Station) { return true; }
            return HostileHere(c.IsHuman, c.IsPet, IsPen(room), IsVentPest(c), AttackedRecently(c), true);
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
        /// One of the station's own people: a Home &amp; Harbor dweller (a human of the friendly NPC team) in our station.
        /// Never a managed bot (they are not on the crew's team) and never a pair of hands; people for the air and eyes.
        /// </summary>
        internal static bool IsDweller(Character c) =>
            c != null && !c.Removed && !c.IsDead && c.IsHuman && c.TeamID == CharacterTeamType.FriendlyNPC && Station != null &&
            (RoomOf(c)?.Submarine ?? c.Submarine) == Station;

        /// <summary>The room someone is in (the ragdoll's when the character is disabled far from every client).</summary>
        internal static Hull RoomOf(Character c) => c == null ? null : Hull(c);

        /// <summary>Hit a crew member or a dweller within <see cref="AttackMemory"/> s (as of the last refresh).</summary>
        private static bool AttackedRecently(Character c) => attackedAt.TryGetValue(c, out double at) && Timing.TotalTime - at < AttackMemory;

        /// <summary>A Home &amp; Harbor vent pest, by its character file's tag (cached per prefab).</summary>
        private static bool IsVentPest(Character c)
        {
            var prefab = c?.Prefab;
            if (prefab == null) { return false; }
            if (!pestPrefabs.TryGetValue(prefab, out bool pest))
            {
                pest = prefab.ConfigElement?.GetAttributeIdentifierArray("Tags", Array.Empty<Identifier>())?.Contains(PestTag) == true;
                pestPrefabs[prefab] = pest;
            }
            return pest;
        }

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
                if (victim.Removed || victim.IsDead || !victim.IsHuman || (!victim.IsOnPlayerTeam && !IsDweller(victim))) { continue; }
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
