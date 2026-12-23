using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Trail"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Trail
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 210;
            public readonly Dictionary<Character, Chase> chase = new Dictionary<Character, Chase>();
            public readonly HashSet<AIObjectiveReturn> redirected = new HashSet<AIObjectiveReturn>();
            public readonly Dictionary<Character, string> lastSkip = new Dictionary<Character, string>();
            public readonly Dictionary<Character, Route> routes = new Dictionary<Character, Route>();
            public readonly Dictionary<Character, Steer> steering = new Dictionary<Character, Steer>();
            public readonly HashSet<Character> guided = new HashSet<Character>();
            public double nextRecord;
            public int guidedTotal;
            public int arrivedTotal;
            public int stuckTotal;
        }
    }
}
