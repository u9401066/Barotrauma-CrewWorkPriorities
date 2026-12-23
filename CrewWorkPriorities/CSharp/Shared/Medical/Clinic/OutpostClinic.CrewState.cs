using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="OutpostClinic"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class OutpostClinic
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 125;
            public readonly HashSet<(Character, Identifier)> said = new HashSet<(Character, Identifier)>();
            public readonly HashSet<(Character, Identifier)> logged = new HashSet<(Character, Identifier)>();
            public readonly HashSet<(Character, Identifier)> queuedSaid = new HashSet<(Character, Identifier)>();
            public double next;
        }
    }
}
