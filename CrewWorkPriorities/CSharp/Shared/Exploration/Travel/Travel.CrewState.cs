using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Travel"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Travel
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 212;
            public readonly Dictionary<Hull, Lock> locks = new Dictionary<Hull, Lock>();
            public readonly Dictionary<Hull, double> gathering = new Dictionary<Hull, double>();
            public readonly Dictionary<Character, double> chasing = new Dictionary<Character, double>();
            public readonly Dictionary<Door, double> pressedAt = new Dictionary<Door, double>();
            public readonly Dictionary<(Door, string), double> doorSaid = new Dictionary<(Door, string), double>();
            public readonly Dictionary<Door, double> doorSkip = new Dictionary<Door, double>();
            public readonly Dictionary<Door, double> shutSaid = new Dictionary<Door, double>();
            public readonly Dictionary<Character, NoExit> noExits = new Dictionary<Character, NoExit>();
            public readonly Dictionary<Character, double> ownerSaid = new Dictionary<Character, double>();
            public ConditionalWeakTable<AIObjectiveGoTo, Exit> exits = new ConditionalWeakTable<AIObjectiveGoTo, Exit>();
            public readonly Dictionary<Character, Chase> chases = new Dictionary<Character, Chase>();
            public int leaves;
            public int trails;
            public int doorsOpened;
            public int outsideOpened;
            public readonly Dictionary<Character, (Submarine To, double At)> goals = new Dictionary<Character, (Submarine, double)>();
            public readonly Dictionary<Character, double> steeredAt = new Dictionary<Character, double>();
        }
    }
}
