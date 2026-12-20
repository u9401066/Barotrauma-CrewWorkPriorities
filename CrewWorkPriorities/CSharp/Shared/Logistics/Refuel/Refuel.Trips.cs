// 2.22.9 (K4, SPEC-2.22.9 §3.11, D-7.2): the refuel trip table (2.20's Dictionary<Item, Job> jobs) is folded into each
// machine's BoardJob.State. The machine's job is made once (JobFor, both with the board deciding and for jobswave2's old
// pick, which never publishes it) and lives as long as the machine is listed, so the swap under way is found from the
// machine itself; the per-machine record is gone with the machine (Tend, the place no longer home, round start).
namespace CrewWorkPriorities
{
    /// <summary>2.22.9 (K4): the swap under way as its machine's board job state.</summary>
    internal static partial class Refuel
    {
        /// <summary>The swap under way at <paramref name="machine"/> (null: none).</summary>
        private static Job TripOf(Machine machine) => machine?.Job?.State as Job;

        /// <summary>Records <paramref name="job"/> as the swap under way at <paramref name="machine"/>.</summary>
        private static void SetTrip(Machine machine, Job job) => JobFor(machine).State = job;

        /// <summary>No swap under way at <paramref name="machine"/> any more.</summary>
        private static void ClearTrip(Machine machine)
        {
            if (machine?.Job != null) { machine.Job.State = null; }
        }

        /// <summary>A bot is on the way with this spare (no allocation: called per spare and machine).</summary>
        private static bool SpareTaken(Barotrauma.Item item)
        {
            foreach (var machine in machines)
            {
                if (TripOf(machine)?.Objective.Spare == item) { return true; }
            }
            return false;
        }
    }
}
