using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SuitRun"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SuitRun
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 197;
            public readonly Dictionary<Character, Evac> evacs = new Dictionary<Character, Evac>();
            public readonly HashSet<(Character, Hull, bool)> evacTold = new HashSet<(Character, Hull, bool)>();
            public readonly HashSet<(Character, Hull, bool)> evacLogged = new HashSet<(Character, Hull, bool)>();
            public readonly HashSet<Character> evacSent = new HashSet<Character>();
            public readonly HashSet<Character> evacInTime = new HashSet<Character>();
            public readonly HashSet<Character> evacTooLate = new HashSet<Character>();
            public readonly HashSet<Character> evacCleared = new HashSet<Character>();
            public readonly HashSet<Character> evacHeld = new HashSet<Character>();
            public int CarriesKept;
            public int CarriesDropped;
            public int DroppedInTime;
            public double pressureRan = double.NaN;
            public double nextUpdate;
            public readonly Dictionary<Hull, Room> roomStates = new Dictionary<Hull, Room>();
            public readonly Dictionary<Hull, float> ownRates = new Dictionary<Hull, float>();
            public readonly Dictionary<Hull, bool> enterable = new Dictionary<Hull, bool>();
            public double sampledAt = double.NegativeInfinity;
            public bool TestOff;
            public readonly Dictionary<Character, Plan> plans = new Dictionary<Character, Plan>();
            public int commits;
            public int switches;
            public int refuges;
            public int rejects;
        }
    }
}
