using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who is "ours". Vanilla's <c>Character.IsOnPlayerTeam</c> is true for Team1 and Team2, the two player teams of a
    /// PvP round. In a campaign Team2 is an enemy: Home &amp; Harbor's attack subs (the loan sharks of "deeply in debt",
    /// the coalition and separatist attacks on our outpost) spawn their crew as Team2. CWP took them for crew on
    /// 12-10: it gave them sidearms and speech, treated them first, called them patients, and never counted them as a
    /// threat, so the turrets and the watch stayed quiet while they boarded. Ours is now the team of the main sub; with
    /// a second player sub (PvP) both player teams stay ours, as before.
    /// </summary>
    internal static class OurTeam
    {
        /// <summary>The crew's team: the main sub's (Team1 or Team2), Team1 without one; None while two player subs exist (both are ours).</summary>
        internal static CharacterTeamType Team
        {
            get
            {
                if (Submarine.MainSubs.Length > 1 && Submarine.MainSubs[1] != null) { return CharacterTeamType.None; }
                var team = Submarine.MainSub?.TeamID ?? CharacterTeamType.Team1;
                return team == CharacterTeamType.Team1 || team == CharacterTeamType.Team2 ? team : CharacterTeamType.Team1;
            }
        }

        /// <summary>On the crew's team (see <see cref="OurTeam"/>): in place of vanilla's <c>IsOnPlayerTeam</c> everywhere in CWP.</summary>
        internal static bool OnOurTeam(this Character c)
        {
            if (c == null || !c.IsOnPlayerTeam) { return false; }
            var ours = Team;
            return ours == CharacterTeamType.None || c.TeamID == ours;
        }
    }
}
