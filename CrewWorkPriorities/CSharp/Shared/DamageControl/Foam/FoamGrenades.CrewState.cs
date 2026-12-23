using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FoamGrenades"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FoamGrenades
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 73;
            public bool? weldLatch;
            public readonly Dictionary<Character, AIObjectiveFoamGrenade> boardRuns = new Dictionary<Character, AIObjectiveFoamGrenade>();
            public readonly List<Item> stored = new List<Item>();
            public double storedNext;
            public int ErrandsWhileWeldBoard;
            public Job job;
            public Gap requested;
            public int requestTries;
            public List<Gap> latest = new List<Gap>();
            public readonly List<(Vector2 Position, double Time)> recent = new List<(Vector2, double)>();
            public double nextTry;
            public int failures;
        }
    }
}
