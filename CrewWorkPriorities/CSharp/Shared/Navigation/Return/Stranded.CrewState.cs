using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Stranded"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Stranded
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 192;
            public readonly Dictionary<Character, double> outsideSince = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> idleSince = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> retry = new Dictionary<Character, double>();
        }
    }
}
