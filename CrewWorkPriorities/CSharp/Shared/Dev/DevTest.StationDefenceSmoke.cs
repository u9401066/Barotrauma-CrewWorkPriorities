// 2.23.0 K2 (docs/design/2.23-STATION.md): the live-check group 守站. Read-only; it compares what the defence says with what the
// leases really do.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>The live-check group of the station's defence (2.23.0).</summary>
    internal static partial class DevTest
    {
        /// <summary>
        /// Group 守站: (a) the alarm is on exactly while the defence isn't quiet, and never with the switch off; (b) five
        /// seconds into an alarm nobody holds a home stock job or a chore the alarm stops.
        /// </summary>
        private static void StationDefenceSmoke()
        {
            Check("守站 (a)：警報和守站狀態一致", StationAlarm.On == (StationDefence.State != StationDefenceState.Quiet) && (Fixes.HomeStationDefence.On || !StationAlarm.On),
                $"警報 {(StationAlarm.On ? "開" : "關")}、狀態 {StationDefence.State}、開關 {(Fixes.HomeStationDefence.On ? "開" : "關")}");
            if (StationDefence.AlarmFor(Timing.TotalTime) < 5.0) { return; }
            foreach (var lease in Leases.Table)
            {
                bool chore = lease.Live && lease.State != LeaseState.Parked && (lease.Kind == WorkKind.Restock || (lease.Kind == WorkKind.Job && StationDefence.Suspends(lease.Offer) != null));
                if (chore) { Check("守站 (b)：警報中沒有人還在做雜事", false, $"{lease.Bot?.Name} 還拿著「{lease.Offer.Label}」"); }
            }
        }
    }
}
