// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §4.4/§4.5). The features the board's risk terms read: the firing lanes of our own turrets
// (Combat/Turrets/FiringLanes), the stay-inside window while an enemy craft fires (Navigation/Return/StayInside, hotfix 2.22.0.1)
// and the known hazards over a room (Exploration/Hazards: radiation and the emitters <Hazards> declares). Board code can't
// call features (tools/structure.txt), so App connects them, once, from Wiring.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>Connects the board's hazard map to the features that know the lanes, the stay-inside window and the hazards.</summary>
    internal static class RiskSources
    {
        /// <summary>Sets HazardMap's three inputs (called once from Wiring.Connect).</summary>
        internal static void Connect()
        {
            HazardMap.LaneAt = (point, user) => FiringLanes.LaneAt(point, user) is FiringLanes.Lane lane ? (lane.Guarded ? 1 : 2) : 0;
            HazardMap.OutsideBarred = () => StayInside.Holds;
            HazardMap.RadiationAt = RadiationAt;
            // 2.22.5 (C0, SPEC-2.22.5 §3.1 W3, §6; K1): the outside hostile term from the open-water threat cache (read by
            // HazardMap only while <IncidentFixes waterparty> is on).
            HazardMap.HostileOutside = Boarding.Water.Danger;
        }

        /// <summary>The worst known hazard over the room's centre for this bot: 0 none (or only a mild one), 1 harmful, 2 lethal.</summary>
        private static int RadiationAt(Character bot, Hull hull)
        {
            if (bot == null || hull == null) { return 0; }
            var h = Hazards.At(bot, hull.WorldPosition, hull);
            return h == null ? 0 : h.Lethal ? 2 : 1;
        }
    }
}
