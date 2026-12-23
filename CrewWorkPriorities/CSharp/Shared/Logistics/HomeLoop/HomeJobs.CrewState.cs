using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HomeJobs"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HomeJobs
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 84;
            public readonly Dictionary<BoardLease, HomeJob> held = new Dictionary<BoardLease, HomeJob>();
            public readonly Dictionary<WorkKey, HomeJob> jobs = new Dictionary<WorkKey, HomeJob>();
            public readonly List<HomeJob> list = new List<HomeJob>();
            public readonly Dictionary<WorkKey, int> failures = new Dictionary<WorkKey, int>();
            public int Published;
            public int Finished;
            public int Withdrawn;
            public int GivenUp;
            public readonly Dictionary<string, int> doneBy = new Dictionary<string, int>();
        }
    }
}
