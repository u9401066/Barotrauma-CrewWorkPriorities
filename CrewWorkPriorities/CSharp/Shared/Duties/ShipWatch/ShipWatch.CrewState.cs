using Barotrauma;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ShipWatch"/> keeps for one crew.</summary>
    internal static partial class ShipWatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 194;
            public double nextStep, lastStep;
            public int Fit;
            public bool Wanted;
            public double MissingSince = double.NaN;
            public Hull post;
            public double postAt = double.NegativeInfinity;
            public AIObjectiveGoTo walk;
            public readonly Dictionary<Character, double> stood = new Dictionary<Character, double>();
            public Character last;
            public int changes;
            public (string Label, double At) left;
            public double total, seated, onRound, working, idle;
        }
    }
}
