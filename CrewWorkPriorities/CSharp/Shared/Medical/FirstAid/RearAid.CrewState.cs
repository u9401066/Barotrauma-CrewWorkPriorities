using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="RearAid"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class RearAid
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 151;
            public readonly Dictionary<Character, double> paused = new Dictionary<Character, double>();
            public readonly Dictionary<(Character, Character), (double Time, bool Result)> cache = new Dictionary<(Character, Character), (double Time, bool Result)>();
            public readonly Dictionary<Character, (Character Patient, double Seen)> started = new Dictionary<Character, (Character Patient, double Seen)>();
        }
    }
}
