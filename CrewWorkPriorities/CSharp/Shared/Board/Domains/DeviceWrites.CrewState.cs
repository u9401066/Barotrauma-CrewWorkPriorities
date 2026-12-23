using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DeviceWrites"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DeviceWrites
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 41;
            public readonly Dictionary<int, Last> last = new Dictionary<int, Last>();
            public readonly List<WriteClash> pending = new List<WriteClash>();
            public int Recorded;
            public int Clashes;
        }
    }
}
