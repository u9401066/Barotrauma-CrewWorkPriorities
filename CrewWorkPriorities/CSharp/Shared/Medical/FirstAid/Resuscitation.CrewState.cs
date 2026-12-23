using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Resuscitation"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Resuscitation
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 160;
            public double arrestSeenAt = double.NegativeInfinity;
            public bool arrestSeen;
            public readonly Dictionary<Character, List<Care>> careLog = new Dictionary<Character, List<Care>>();
            public readonly Dictionary<Character, List<(double At, Character By)>> cprSeen = new Dictionary<Character, List<(double, Character)>>();
            public readonly Dictionary<Character, double> cprNoted = new Dictionary<Character, double>();
            public readonly Dictionary<(Character, Character), (double At, Identifier Saver)> lifeCuts = new Dictionary<(Character, Character), (double, Identifier)>();
            public readonly Dictionary<(Character, Character), (double At, bool Can)> saverSeen = new Dictionary<(Character, Character), (double, bool)>();
            public readonly Dictionary<Character, double> lifeNoted = new Dictionary<Character, double>();
            public int Probing;
            public double roundStart = double.NaN;
            public double lastOuting = double.NegativeInfinity;
            public bool briefed;
            public bool guestsSaid;
            public string briefMission;
            public readonly HashSet<Character> outside = new HashSet<Character>();
            public readonly Dictionary<Character, double> outingTold = new Dictionary<Character, double>();
            public readonly Dictionary<Character, Fetch> fetches = new Dictionary<Character, Fetch>();
            public readonly Dictionary<(Character, Character), double> selfFetched = new Dictionary<(Character, Character), double>();
            public int runnersSent;
            public int selfFetches;
            public int callsMade;
            public readonly Dictionary<AIObjective, bool> fetchStarts = new Dictionary<AIObjective, bool>();
            public readonly Dictionary<Character, Vigil> vigils = new Dictionary<Character, Vigil>();
            public double nextUpdate;
            public int cprStarted;
            public int watchSaid;
        }
    }
}
