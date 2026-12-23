using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="AIObjectiveLeaveSub"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal sealed partial class AIObjectiveLeaveSub
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 1;
            public readonly Dictionary<Character, (string Text, double At)> lastLog = new Dictionary<Character, (string, double)>();
            public readonly Dictionary<Character, double> heading = new Dictionary<Character, double>();
        }
    }
}
