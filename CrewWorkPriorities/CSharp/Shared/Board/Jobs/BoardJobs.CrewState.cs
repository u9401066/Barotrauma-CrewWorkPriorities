using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BoardJobs"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BoardJobs
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 14;
            public readonly int[] granted = new int[ChoreGroups.Length + 1];
            public int endDone;
            public int endFailed;
            public int endTaken;
            public int endHanded;
            public int endBroken;
            public int endStuck;
            public int endOther;
            public readonly Dictionary<int, int> admittedBySource = new Dictionary<int, int>();
            public int admitted;
            public readonly HashSet<WorkKey> cappedKeys = new HashSet<WorkKey>();
            public readonly Dictionary<WorkKey, (double Since, double Seen)> liveSince = new Dictionary<WorkKey, (double, double)>();
            public readonly Dictionary<WorkKey, double> restUntil = new Dictionary<WorkKey, double>();
            public readonly HashSet<int> cappedNow = new HashSet<int>();
            public readonly HashSet<int> cappedLast = new HashSet<int>();
            public readonly HashSet<int> cappedPreventNow = new HashSet<int>();
            public readonly HashSet<int> cappedPreventLast = new HashSet<int>();
            public readonly List<WorkKey> staleKeys = new List<WorkKey>();
            public readonly Dictionary<(WorkKey Key, object About), (int Count, double At, double Until)> emptied = new Dictionary<(WorkKey, object), (int, double, double)>();
            public int EmptyGrants;
            public readonly List<LegacyRun> legacyRuns = new List<LegacyRun>();
            public bool? wave2Switch;
            public int LegacyRuns;
            public readonly HashSet<AIObjective> carried = new HashSet<AIObjective>();
            public readonly Dictionary<WorkKey, BoardJob> jobs = new Dictionary<WorkKey, BoardJob>();
            public readonly HashSet<WorkKey> heard = new HashSet<WorkKey>();
            public readonly Dictionary<BoardLease, BoardJob> leased = new Dictionary<BoardLease, BoardJob>();
            public int Published;
            public int Withdrawn;
        }
    }
}
