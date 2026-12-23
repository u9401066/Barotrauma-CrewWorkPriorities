using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SelfRescue"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SelfRescue
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 171;
            public readonly Dictionary<Character, List<Block>> blocks = new Dictionary<Character, List<Block>>();
            public readonly Dictionary<Character, AIObjectiveBreach> breaches = new Dictionary<Character, AIObjectiveBreach>();
            public readonly Dictionary<Character, double> cooldowns = new Dictionary<Character, double>();
            public readonly Dictionary<Hull, bool> walkable = new Dictionary<Hull, bool>();
        }
    }
}
