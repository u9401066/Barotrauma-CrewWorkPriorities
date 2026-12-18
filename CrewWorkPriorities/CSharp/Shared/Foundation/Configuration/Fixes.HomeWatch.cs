// contract 2.22.8 C0 (FIXPLAN-1218 §3.1, package K6 station maintenance). Frozen after C0: the integrator owns this part; K6
// reads both switches (and <BoardFixes dockhulls>, 8S-3, in Fixes.Board.cs). Restore, applies at once, off in a legacy round.
namespace CrewWorkPriorities
{
    /// <summary>&lt;HomeFixes&gt; (2.22.8, K6): station maintenance from the 12-18 rounds.</summary>
    internal static partial class Fixes
    {
        /// <summary>
        /// keepwatch (2.22.8 C0, FIXPLAN-1218 §3.1 8S-1; K6; Restore; applies now): The watch holder counts as present
        /// while aboard and within its leash, whatever it is doing; its watch objective is put back after vanilla clears
        /// it; no watch change while the ship is in combat or flooding. Off: the 2.22.7 watch.
        /// </summary>
        public static readonly Switch HomeKeepWatch = Add("HomeFixes", "keepwatch", true, "留船值班不亂換人");
        /// <summary>
        /// stationpatient (2.22.8 C0, FIXPLAN-1218 §3.1 8S-2; K6; Restore; applies now): A player hurt at the station gets
        /// a medic at a bed (the ship's or the station's) or a stated reason within 30 seconds; the watch tether gives way
        /// for a player in serious condition. Off: the 2.22.7 station care.
        /// </summary>
        public static readonly Switch HomeStationPatient = Add("HomeFixes", "stationpatient", true, "哨站傷患有醫官或理由");
    }
}
