using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="LevelDangers"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class LevelDangers
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 107;
            public readonly List<Spot> spots = new List<Spot>();
            public readonly Dictionary<Character, (double At, List<Spot> Near)> nearby = new Dictionary<Character, (double, List<Spot>)>();
            public readonly Dictionary<Character, double> touched = new Dictionary<Character, double>();
            public Level scanned;
            public int learnt;
            public int avoided;
        }
    }
}
