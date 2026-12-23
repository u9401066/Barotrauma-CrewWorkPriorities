using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Leases"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Leases
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 104;
            public readonly HashSet<int> illegalSaid = new HashSet<int>();
            public BoardLease checking;
            public int IllegalWrites;
            public int travelling;
            public readonly Dictionary<(int Bot, WorkKey Key), double> stalled = new Dictionary<(int, WorkKey), double>();
            public readonly List<BoardLease> all = new List<BoardLease>();
            public readonly Dictionary<WorkKey, BoardLease> byKey = new Dictionary<WorkKey, BoardLease>();
            public readonly Dictionary<Character, List<BoardLease>> byBot = new Dictionary<Character, List<BoardLease>>();
            public readonly Dictionary<WorkKey, int> epochs = new Dictionary<WorkKey, int>();
            public int lastId;
            public int TetherCount;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 105;
            public Tracked<LeasePhase, LeaseMove> mirror;
        }
    }
}
