using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 任務要救的人 (2.20.7): someone whose death fails the mission. Vanilla's escort missions list theirs (an escortee
    /// who turned terrorist is no passenger any more), abandoned outposts their hostages, and NTCS Mission Expansion's crew
    /// rescue (ntme_crewrescue, a wreck mission) spawns survivors from its "ntme_survivor" NPC and marks them escorted. Such
    /// a patient's treatment is never "kept for the crew" (<see cref="Passengers.Ration"/>): in play a rescued survivor
    /// still had the anabolic steroids held back while her mission depended on her. <see cref="RescueAhead"/> is the mission
    /// of the round with someone still to be brought in alive, for the medic's brief (2.26.0: <see cref="SomeoneAway"/>; an
    /// escort's people sit in our own boat from the start).
    /// </summary>
    internal static partial class Patients
    {
        private static readonly Identifier NtmeSurvivor = "ntme_survivor".ToIdentifier(), NtmeRescue = "ntme_crewrescue".ToIdentifier();
        private static Dictionary<Character, (double At, bool Critical)> missionCache => Mine.missionCache;

        /// <summary>The round's missions (none outside a round).</summary>
        private static IEnumerable<Mission> Missions() => GameMain.GameSession?.Missions ?? Enumerable.Empty<Mission>();

        /// <summary>
        /// A passenger or dweller whose death fails a mission of this round: an escort mission's own, an abandoned outpost's
        /// hostage, NTCS Mission Expansion's survivor, or escorted while a mission that brings people back is on. Kept a second.
        /// </summary>
        internal static bool MissionCritical(Character c)
        {
            if (c == null || c.Removed || c.IsDead || !Outsider(c)) { return false; }
            double now = GameClock.Now;
            if (missionCache.TryGetValue(c, out var known) && now - known.At < 1.0) { return known.Critical; }
            if (missionCache.Count > 64) { missionCache.Clear(); }
            bool critical = MissionOf(c) != null;
            missionCache[c] = (now, critical);
            return critical;
        }

        /// <summary>The mission this one's life belongs to (its name for the log), or null.</summary>
        internal static string MissionOf(Character c)
        {
            if (c == null) { return null; }
            bool survivor = c.HumanPrefab?.Identifier == NtmeSurvivor;
            foreach (var m in Missions())
            {
                if (m is EscortMission escort && escort.characters.Contains(c) && !escort.terroristCharacters.Contains(c)) { return Name(m); }
                if (m is AbandonedOutpostMission outpost && outpost.requireRescue.Contains(c)) { return Name(m); }
                if ((survivor || c.IsEscorted) && BringsBack(m)) { return Name(m); }
            }
            return null;
        }

        /// <summary>
        /// An abandoned outpost's hostage of this round (its requireRescue), once brought home (aboard, or into our station
        /// while it is home). Vanilla spawns them as friendly NPCs and never marks them escorted, so they were nobody's
        /// patient: brought aboard in arrest they got no first aid, CPR or surgery while the mission failed with their death.
        /// A passenger from then on (<see cref="Passengers.IsPassenger"/>). Not while still in the outpost: the first-aid
        /// dispatch would send a medic from the sub into the hostile outpost. Only the missions' own lists, nothing that asks
        /// who is a patient (it is asked by that).
        /// </summary>
        internal static bool Hostage(Character c)
        {
            if (c == null || !HomeScope.IsAtHome(c)) { return false; }
            foreach (var m in Missions())
            {
                if (m is AbandonedOutpostMission outpost && outpost.requireRescue.Contains(c)) { return true; }
            }
            return false;
        }

        /// <summary>A mission of the round whose people are still to be brought back alive: hostages, a crew rescue, an escort's guest who fell out (null: none).</summary>
        internal static Mission RescueAhead() => Missions().FirstOrDefault(m => BringsBack(m) && SomeoneAway(m));

        /// <summary>An escort with all its people at home (null: none).</summary>
        internal static Mission EscortAboard() => Missions().FirstOrDefault(m => m is EscortMission && !SomeoneAway(m));

        /// <summary>
        /// 2.26.0: someone of the mission is still to be brought in. Vanilla puts an escort's people into the player's boat at the
        /// start, so there it takes one who fell out; hostages wait in their outpost. Who a crew rescue looks for isn't known
        /// before the wreck: always. Only for the brief: whose medicine isn't held back goes by <see cref="BringsBack"/>.
        /// </summary>
        internal static bool SomeoneAway(Mission m) =>
            !(m is EscortMission || (m is AbandonedOutpostMission outpost && outpost.requireRescue.Count > 0)) || StillAway(m).Any();

        /// <summary>
        /// Those of an escort or of an outpost's hostages who are alive and not at home. A guest in a place docked to us isn't
        /// away either (as vanilla counts them delivered), and one who turned on the crew is no guest any more; one only planned
        /// to is counted, or the brief would give him away.
        /// </summary>
        internal static IEnumerable<Character> StillAway(Mission m)
        {
            IEnumerable<Character> people = m switch
            {
                EscortMission escort => escort.characters.Where(c => !c.HasTeamChange("terrorist") && c.Submarine?.DockedTo.Any(WorldState.IsCrewSub) != true),
                AbandonedOutpostMission outpost => outpost.requireRescue,
                _ => Enumerable.Empty<Character>(),
            };
            return people.Where(c => !c.Removed && !c.IsDead && !HomeScope.IsAtHome(c));
        }

        /// <summary>Brings people back alive: an escort, an outpost's hostages, NTCS Mission Expansion's crew rescue, or a mission whose type or tags say rescue.</summary>
        internal static bool BringsBack(Mission m)
        {
            if (m == null) { return false; }
            if (m is EscortMission || (m is AbandonedOutpostMission outpost && outpost.requireRescue.Count > 0)) { return true; }
            var prefab = m.Prefab;
            if (prefab == null) { return false; }
            return prefab.Identifier == NtmeRescue || Rescue(prefab.Type.Value) || prefab.Tags.Any(t => Rescue(t.Value));
        }

        private static bool Rescue(string word) => word != null && word.Contains("rescue", StringComparison.OrdinalIgnoreCase);

        /// <summary>The mission's name as the game shows it.</summary>
        internal static string Name(Mission m) => m?.Name?.Value is string name && name.Length > 0 ? name : m?.Prefab?.Identifier.Value ?? "?";
    }
}
