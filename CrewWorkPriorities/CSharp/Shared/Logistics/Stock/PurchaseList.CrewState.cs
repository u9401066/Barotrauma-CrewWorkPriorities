using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PurchaseList"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PurchaseList
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 146;
            public double staySince = double.NaN;
            public bool said;
            public readonly List<string> scratch = new List<string>();
        }
    }
}
