// contract 2.22.2 C0 (SPEC-2.22.2.md M3; ADDENDUM §19.2, C5, C24, C25). Owner after fan-out: K3 (refines PlaceOf's Away into
// Water / EnemyVessel / OtherVessel / Outpost / Wreck / Ruin and moves the friend-or-foe callers onto IsCrew). Frozen: the
// signatures and the Place values (append only). IsCrew delegates to OurTeam and never re-derives the PvP rule.
// Ref R18: SubmarineInfo.cs Type, SubmarineEncounterMission.cs Team, Content/Missions.xml teams; Ref R19:
// HumanAIController.cs IsFriendly, Character.cs IsFriendly (API use).
using Barotrauma;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>Where a character is, for the crew (ADDENDUM §19.2; refines HomeScope's Away).</summary>
    internal enum Place
    {
        /// <summary>On a home sub (HomeScope).</summary>
        Home = 0,
        /// <summary>In our station.</summary>
        Station,
        /// <summary>Elsewhere, not refined (the C0 base mapping; K3 refines it into the values below).</summary>
        Away,
        /// <summary>In no hull.</summary>
        Water,
        /// <summary>On a sub that is not an outpost and whose team is not ours (by IsCrew).</summary>
        EnemyVessel,
        /// <summary>On a sub that is neither ours nor hostile.</summary>
        OtherVessel,
        /// <summary>In an outpost.</summary>
        Outpost,
        /// <summary>In a wreck.</summary>
        Wreck,
        /// <summary>In a ruin.</summary>
        Ruin,
    }

    /// <summary>
    /// One owner of friend or foe and of where someone is (SPEC M3, ADDENDUM §19.2). C0: IsCrew is OurTeam's answer and
    /// PlaceOf the base mapping (Home, Station, Away), so nothing changes until K3 refines them.
    /// </summary>
    internal static class Sides
    {
        /// <summary>The character is crew (our team by OurTeam; in PvP both teams are, C24).</summary>
        public static bool IsCrew(Character c) => c != null && c.OnOurTeam();

        /// <summary>
        /// Vanilla's "friendly to me" (HumanAIController.IsFriendly, ds_all.cs 74184 @ v1.15.40.0: team, pets, prisoners,
        /// husk disguise, campaign NPC factions). The lane and shooter tests ask it about the crewmates in a shot.
        /// </summary>
        public static bool Friendly(Character me, Character other) => HumanAIController.IsFriendly(me, other);

        /// <summary>Vanilla's plain team-and-species test (Character.IsFriendly(other), ds_all.cs 9778 @ v1.15.40.0).</summary>
        public static bool SameSide(Character me, Character other) => me.IsFriendly(other);

        /// <summary>
        /// Hostile to this bot (SPEC M3): not friendly by vanilla (<see cref="Friendly"/>), alive and awake, with CWP's two
        /// overrides: a downed husk that doesn't regenerate stays hostile (WorldState.StaysHostile), and a pet or a
        /// character with locked hands (cuffed, surrendered) never is.
        /// </summary>
        public static bool Hostile(Character bot, Character other) =>
            bot != null && other != null && other != bot && !other.Removed && !other.IsDead && (!other.IsUnconscious || WorldState.StaysHostile(other)) &&
            !other.IsPet && !other.LockHands && !Friendly(bot, other);

        /// <summary>
        /// Hostile to the crew as a whole (no one bot asking): alive (or down but getting back up), not a pet, not cuffed,
        /// not crew and not a friendly NPC. The definition WorldState.IsHostile had until 2.22.2 (it asks this now).
        /// </summary>
        public static bool HostileToCrew(Character c) =>
            c != null && !c.Removed && !c.IsDead && (!c.IsUnconscious || WorldState.StaysHostile(c)) && !c.IsPet && !c.LockHands &&
            !IsCrew(c) && c.TeamID != CharacterTeamType.FriendlyNPC;

        /// <summary>
        /// Where the character is (ADDENDUM §19.2, C25): in no room → Water; else where its room's sub is
        /// (<see cref="PlaceOf(Submarine)"/>). Away is no longer returned (HomeScope's own Away is unchanged).
        /// </summary>
        public static Place PlaceOf(Character c)
        {
            if (c == null) { return Place.Water; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            return hull == null ? Place.Water : PlaceOf(hull.Submarine);
        }

        /// <summary>
        /// Where a room of this sub is: a crew sub → Home, our own outpost → Station (2.22.10, §3.6 "Place of a character": the
        /// one owner of the question; HomeScope.PlaceOf reads this); then by the sub's vanilla type
        /// (SubmarineInfo.Type, ds_all.cs 163455 @ v1.15.40.0): an outpost or outpost module → Outpost, a wreck → Wreck, a
        /// ruin → Ruin, a beacon or the respawn shuttle → OtherVessel; then a hostile team → EnemyVessel (<see cref="IsEnemyVessel"/>); else
        /// OtherVessel. No sub (a level wall's cave) → Water.
        /// </summary>
        public static Place PlaceOf(Submarine sub)
        {
            if (sub == null) { return Place.Water; }
            switch (HomeScope.Classify(sub))
            {
                case HomePlace.Sub: return Place.Home;
                case HomePlace.Station: return Place.Station;
            }
            switch (sub.Info?.Type)
            {
                case SubmarineType.Outpost:
                case SubmarineType.OutpostModule: return Place.Outpost;
                case SubmarineType.Wreck: return Place.Wreck;
                case SubmarineType.Ruin: return Place.Ruin;
                case SubmarineType.BeaconStation: return Place.OtherVessel;
            }
            // 2.22.2 review fix (Ref R18): vanilla's multiplayer respawn shuttle keeps TeamID None (it is created with
            // new Submarine(shuttleInfo, true) and never given a team, Barotrauma/BarotraumaShared/SharedSource/Networking/
            // RespawnManager.cs:138 @ v1.15.40.0): it is ours, never an enemy vessel.
            if (sub.IsRespawnShuttle) { return Place.OtherVessel; }
            return HostileTeam(sub.TeamID) ? Place.EnemyVessel : Place.OtherVessel;
        }

        /// <summary>
        /// An enemy vessel (§19.2): a loaded sub that is not home, not an outpost, wreck, ruin or beacon, whose team is neither
        /// ours (by OurTeam, so never in PvP: C24) nor a friendly NPC's. Vanilla's hostile encounter missions put their sub in
        /// "Team2" (Content/Missions.xml, the SubmarineEncounterMission entries; SubmarineEncounterMission sets
        /// MissionSub.TeamID = Team, ds_all.cs 30101 @ v1.15.40.0); the friendly ones in "FriendlyNPC".
        /// </summary>
        public static bool IsEnemyVessel(Submarine sub) => sub != null && !sub.Removed && PlaceOf(sub) == Place.EnemyVessel;

        /// <summary>
        /// A team hostile to the crew: not ours by <see cref="OurTeam.Team"/> (None in PvP: both player teams are ours, as
        /// OurTeam.OnOurTeam answers for characters) and not FriendlyNPC.
        /// </summary>
        public static bool HostileTeam(CharacterTeamType team)
        {
            if (team == CharacterTeamType.FriendlyNPC) { return false; }
            bool player = team == CharacterTeamType.Team1 || team == CharacterTeamType.Team2;
            var ours = OurTeam.Team;
            return !(player && (ours == CharacterTeamType.None || team == ours));
        }

        /// <summary>A character in the water this close to an enemy vessel's hull (px, 30 m) counts as at it (§19.3, §20.1).</summary>
        public const float NearHull = 3000f;

        /// <summary>
        /// An able hostile (ADDENDUM §19.3): a human, alive, enabled, not incapacitated, hands not locked, not crew by
        /// <see cref="IsCrew"/> and not a friendly NPC. Server truth (APPROX A12: one down may get up again).
        /// </summary>
        public static bool AbleHostile(Character c) =>
            c != null && !c.Removed && c.Enabled && !c.IsDead && c.IsHuman && !c.IsIncapacitated && !c.LockHands && !IsCrew(c) &&
            c.TeamID != CharacterTeamType.FriendlyNPC;

        /// <summary>
        /// The enemy vessel <paramref name="c"/> is on (its room's sub), or in the water within <see cref="NearHull"/> of
        /// (§20.1); null: none.
        /// </summary>
        public static Submarine VesselOf(Character c)
        {
            if (c == null) { return null; }
            var hull = c.CurrentHull ?? c.AnimController?.CurrentHull;
            if (hull != null) { return IsEnemyVessel(hull.Submarine) ? hull.Submarine : null; }
            foreach (var sub in Submarine.Loaded)
            {
                if (IsEnemyVessel(sub) && HullDistance(sub, c.WorldPosition) <= NearHull) { return sub; }
            }
            return null;
        }

        /// <summary>Px from a point to the sub's bounding box (0 inside it), measured as Gunnery's craft gap measures boxes.</summary>
        public static float HullDistance(Submarine sub, Vector2 point)
        {
            var b = sub.Borders;
            float left = sub.WorldPosition.X + b.X, top = sub.WorldPosition.Y + b.Y;
            float dx = Math.Max(0f, Math.Max(left - point.X, point.X - (left + b.Width)));
            float dy = Math.Max(0f, Math.Max(top - b.Height - point.Y, point.Y - top));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>The words for a place ("在敵船", "在水裡", …).</summary>
        public static string Words(Place place) => place switch
        {
            Place.Home => "在船上",
            Place.Station => "在哨站",
            Place.Water => "在船外",
            Place.EnemyVessel => "在敵船",
            Place.OtherVessel => "在別的船",
            Place.Outpost => "在前哨站",
            Place.Wreck => "在沉船",
            Place.Ruin => "在遺跡",
            _ => "在外面",
        };
    }
}
