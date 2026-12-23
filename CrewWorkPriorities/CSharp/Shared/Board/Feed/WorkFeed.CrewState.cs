using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="WorkFeed"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class WorkFeed
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 223;
            public readonly Dictionary<WorkKey, FeedEntry> entries = new Dictionary<WorkKey, FeedEntry>();
            public readonly List<FeedEntry> order = new List<FeedEntry>();
            public readonly Queue<WorkOffer> deferred = new Queue<WorkOffer>();
            public int delivering;
            public long sequence;
            public int live;
            public int DeferredCount;
            public int DeferredLost;
            public int DroppedCount;
        }
    }
}
