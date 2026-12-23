using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Sidearm"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Sidearm
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 179;
            public BoardLease grantLease;
            public readonly Dictionary<Character, Want> ownWants = new Dictionary<Character, Want>();
            public readonly Dictionary<Character, Want> handWants = new Dictionary<Character, Want>();
            public readonly List<Character> settling = new List<Character>();
            public double nextLook;
            public readonly Dictionary<Character, Locked> locks = new Dictionary<Character, Locked>();
            public readonly Dictionary<Character, double> nextReview = new Dictionary<Character, double>();
            public int switches;
            public readonly HashSet<Character> noPistol = new HashSet<Character>();
            public readonly Dictionary<(Character, Item), double> failed = new Dictionary<(Character, Item), double>();
            public readonly Dictionary<Character, double> ammoRetry = new Dictionary<Character, double>();
            public readonly HashSet<Character> short_ = new HashSet<Character>();
            public double nextReport;
        }
    }
}
