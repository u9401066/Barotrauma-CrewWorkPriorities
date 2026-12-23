using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="IncidentBook"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class IncidentBook
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 93;
            public readonly int[] begun = new int[KindCount];
            public readonly int[] contained = new int[KindCount];
            public readonly int[] unstaffed = new int[KindCount];
            public readonly int[] waited = new int[KindCount];
            public readonly Dictionary<(IncidentKind, int), Run> runs = new Dictionary<(IncidentKind, int), Run>();
            public long tick;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 94;
            public Tracked<IncidentState, IncidentEvent> enemy;
            public Tracked<IncidentState, IncidentEvent> breach;
            public Tracked<IncidentState, IncidentEvent> fire;
            public Tracked<IncidentState, IncidentEvent> casualty;
        }
    }
}
