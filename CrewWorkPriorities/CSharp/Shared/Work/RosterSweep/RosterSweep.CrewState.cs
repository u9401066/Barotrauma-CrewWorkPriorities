using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="RosterSweep"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class RosterSweep
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 162;
            public readonly int[] claimsBy = new int[SourceSlots];
            public readonly int[] claimsOnBoardBy = new int[SourceSlots];
            public Level countsOf;
            public readonly Dictionary<WorkKey, Errand> errands = new Dictionary<WorkKey, Errand>();
            public double nextScan;
            public readonly Dictionary<(string Site, ushort Bot), Verdict> verdicts = new Dictionary<(string, ushort), Verdict>();
            public readonly HashSet<string> asked = new HashSet<string>();
            public readonly Dictionary<(string Site, ushort Bot), BoardLease> told = new Dictionary<(string, ushort), BoardLease>();
            public Level recordsOf;
        }
    }
}
