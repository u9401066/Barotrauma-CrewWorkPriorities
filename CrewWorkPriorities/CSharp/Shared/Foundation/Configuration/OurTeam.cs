using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Who is "ours". Vanilla's <c>Character.IsOnPlayerTeam</c> is true for Team1 and Team2, the two player teams of a
    /// PvP round. In a campaign Team2 is an enemy: Home &amp; Harbor's attack subs (the loan sharks of "deeply in debt",
    /// the coalition and separatist attacks on our outpost) spawn their crew as Team2. CWP took them for crew on
    /// 12-10: it gave them sidearms and speech, treated them first, called them patients, and never counted them as a
    /// threat, so the turrets and the watch stayed quiet while they boarded. Ours is the team of the main sub, also with a second
    /// main sub: vanilla's enemy-sub missions (SubmarineEncounterMission) put their sub in MainSubs[1] too. In a PvP round
    /// nobody is asked: CWP leaves that mode alone (<see cref="PlayMode.LeftAlone"/>).
    /// </summary>
    internal static class OurTeam
    {
        /// <summary>The crew's team: the main sub's (Team1 or Team2), Team1 without one.</summary>
        internal static CharacterTeamType Team
        {
            get
            {
                var team = Submarine.MainSub?.TeamID ?? CharacterTeamType.Team1;
                return team == CharacterTeamType.Team1 || team == CharacterTeamType.Team2 ? team : CharacterTeamType.Team1;
            }
        }

        /// <summary>On the crew's team (see <see cref="OurTeam"/>): in place of vanilla's <c>IsOnPlayerTeam</c> everywhere in CWP.</summary>
        internal static bool OnOurTeam(this Character c) => c != null && c.IsOnPlayerTeam && c.TeamID == Team;
    }
}
