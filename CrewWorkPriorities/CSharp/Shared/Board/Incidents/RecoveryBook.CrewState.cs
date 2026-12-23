using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="RecoveryBook"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class RecoveryBook
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 154;
            public readonly Dictionary<(RecoveryItemKind, int), SharedItem> shared = new Dictionary<(RecoveryItemKind, int), SharedItem>();
            public readonly Dictionary<int, Seen> seen = new Dictionary<int, Seen>();
            public readonly List<(int Key, IncidentState State)> incidents = new List<(int, IncidentState)>();
            public readonly List<int>[] openKeys = { new List<int>(), new List<int>(), new List<int>() };
            public readonly List<(int Run, double First, IncidentState State)> vanished = new List<(int, double, IncidentState)>();
            public readonly int[] activeKinds = new int[ItemKinds];
            public readonly int[] stuck = new int[ItemKinds];
            public readonly HashSet<int> covered = new HashSet<int>();
            public readonly int[] lastContained = { -1, -1, -1 };
            public int Opened;
            public int Completed;
            public int Overdue;
            public int GaveUp;
            public string TopStuck = "";
            public readonly Dictionary<int, Checklist> lists = new Dictionary<int, Checklist>();
            public readonly List<Checklist> order = new List<Checklist>();
            public readonly List<int> ended = new List<int>();
            public long tick;
            public double MaxUnquiet;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 155;
            public Tracked<RecoveryState, RecoveryEvent> machine;
            public float machineDeadline;
        }
    }
}
