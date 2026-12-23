using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BloodTypes"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BloodTypes
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 12;
            public Character typingTarget;
            public BoardLease testLease;
            public (Character Medic, AIObjectiveBloodTest Objective, double Started) test;
            public readonly Dictionary<Character, double> notBefore = new Dictionary<Character, double>();
            public double nextTest;
            public readonly HashSet<Character> stale = new HashSet<Character>();
            public readonly Dictionary<string, string> known = new Dictionary<string, string>();
            public readonly Dictionary<Character, string> thisRound = new Dictionary<Character, string>();
            public string loadedFor;
        }
    }
}
