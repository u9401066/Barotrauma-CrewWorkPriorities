using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Supplies"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Supplies
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 198;
            public readonly Dictionary<Character, Gauge> gauges = new Dictionary<Character, Gauge>();
            public readonly Dictionary<string, double> called = new Dictionary<string, double>();
            public readonly Dictionary<Character, float> leaving = new Dictionary<Character, float>();
            public double nextUpdate;
            public int notices;
            public int left;
            public readonly Dictionary<Character, (float Distance, double At)> progress = new Dictionary<Character, (float, double)>();
        }
    }
}
