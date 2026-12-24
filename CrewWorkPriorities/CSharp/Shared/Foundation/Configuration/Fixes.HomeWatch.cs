// contract 2.22.8 C0 (FIXPLAN-1218 §3.1, package K6 station maintenance). Frozen after C0: the integrator owns this part; K6
// reads the switch (and <BoardFixes dockhulls>, 8S-3, in Fixes.Board.cs). Restore, applies at once.
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.8, K6): station maintenance from the 12-18 rounds.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// stationpatient (2.22.8 C0, FIXPLAN-1218 §3.1 8S-2; K6; Restore; applies now): A player hurt at the station gets
        /// a medic at a bed (the ship's or the station's) or a stated reason within 30 seconds. Off: the 2.22.7 station care.
        /// </summary>
        public static readonly Switch HomeStationPatient = Add("HomeFixes", "stationpatient", true, "哨站傷患有醫官或理由");
    }
}
