using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Sortie briefings: hostile evidence, safety stops and a finite crew with competing roles.</summary>
    internal static partial class DevTest
    {
        internal static void AssaultPlanChecks()
        {
            const CharacterTeamType ours = CharacterTeamType.Team1, other = CharacterTeamType.Team2;
            Check("出擊：敵我隊互換仍認得對手，中立、同隊和友善哨站不因有人作亂變成目標",
                Boarding.AssaultOpponent(ours, other, false) && Boarding.AssaultOpponent(other, ours, false) &&
                !Boarding.AssaultOpponent(ours, other, true) && !Boarding.AssaultOpponent(ours, ours, false) &&
                !Boarding.AssaultOpponent(ours, CharacterTeamType.FriendlyNPC, false) &&
                !Boarding.AssaultOpponent(ours, (CharacterTeamType)0, false));
            Check("出擊：站點要有已目擊的敵方人員，附近敵船的事故不能當成站內目擊",
                Boarding.AssaultContact(true, null, true, true) &&
                !Boarding.AssaultContact(true, IncidentState.Working, false, true) &&
                !Boarding.AssaultContact(true, null, false, false));
            Check("出擊：只有正在追蹤的敵船可列入，未知、已結案與已消失者不列",
                Boarding.AssaultContact(false, IncidentState.Contained, false, true) &&
                !Boarding.AssaultContact(false, null, false, true) &&
                !Boarding.AssaultContact(false, IncidentState.Closed, true, true) &&
                !Boarding.AssaultContact(false, IncidentState.Retired, true, true) &&
                !Boarding.AssaultContact(false, IncidentState.Contained, false, false));
            Check("出擊：交火、尚未壓制、出艙封鎖和急救都要暫緩，確認壓制後才能考慮",
                Boarding.AssaultDanger(false, IncidentState.Working, false, false).Length > 0 &&
                Boarding.AssaultDanger(false, IncidentState.Assigned, false, false).Length > 0 &&
                Boarding.AssaultDanger(true, null, true, false).Length > 0 &&
                Boarding.AssaultDanger(false, IncidentState.Contained, false, true).Length > 0 &&
                Boarding.AssaultDanger(false, IncidentState.Contained, false, false).Length == 0 &&
                Boarding.AssaultDanger(false, IncidentState.Recovered, false, false).Length == 0);

            var crew = new Boarding.AssaultCrew(1, 2);
            crew.Consider(1, "留守", 100f, false, false, false);
            crew.Consider(2, "領隊", 100f, false, false, false);
            crew.Consider(3, "醫護", 99f, false, false, true);
            crew.Consider(4, "同行", 95f, true, true, false);
            crew.Consider(4, "同一人", 95f, false, false, false);
            crew.Consider(5, "搬運", 90f, true, false, false);
            crew.Consider(6, "甲", 25f, false, false, false);
            crew.Consider(7, "乙", 80f, false, false, false);
            Check("出擊：護衛只算已能戰的同行者，醫護、隊長、留守和既有同伴各占一人",
                crew.Guards.Count == 1 && crew.Guards[0] == "同行" && crew.Medic == "醫護" &&
                crew.Available(2) == 2 && crew.Suggestions(2, 2) == "乙、甲");
            Check("出擊：多留一人就少一個補位，無法守船時不建議出動",
                crew.Available(3) == 1 && crew.Suggestions(2, 3) == "乙" && crew.Holds(4) &&
                crew.Available(4) == 0 && !crew.Holds(5) && crew.Suggestions(1, 5).Length == 0);
            var unknown = new Boarding.AssaultPlan(0, 0, 0, 0, false, false, "", "", "");
            Check("出擊：目標不明時攔下，仍保留至少一人份的裝備盤點",
                !unknown.TargetKnown && unknown.Blocked && unknown.Fighters == 1);
        }
    }
}
