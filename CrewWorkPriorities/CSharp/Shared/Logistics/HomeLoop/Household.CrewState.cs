using Barotrauma;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Household"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Household
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 87;
            public double nextStep;
            public int saidStay;
            public int hisStay;
            public double hisAt = double.NegativeInfinity;
            public double wordAt = double.NegativeInfinity;
            public readonly HashSet<Character> downSaid = new HashSet<Character>();
        }
    }
}
