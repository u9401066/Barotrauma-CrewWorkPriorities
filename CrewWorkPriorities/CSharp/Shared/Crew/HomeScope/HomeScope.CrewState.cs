using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HomeScope"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HomeScope
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 86;
            public readonly HashSet<Hull> pens = new HashSet<Hull>();
            public double pensUntil;
            public readonly HashSet<Item> residentRepairs = new HashSet<Item>();
            public double residentsAt = double.NegativeInfinity;
            public readonly Dictionary<Character, double> attackedAt = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> brokeAt = new Dictionary<Character, double>();
            public readonly List<Character> stationIntruders = new List<Character>();
            public readonly Dictionary<Character, int> outsideLooks = new Dictionary<Character, int>();
            public readonly Dictionary<Item, HomePlace> origins = new Dictionary<Item, HomePlace>();
            public bool unrecordedSaid;
            public bool undockedThisRound;
            public bool lentSaid;
            public bool EndTagged;
            public readonly HashSet<Character> stationWorkers = new HashSet<Character>();
            public readonly Dictionary<Character, double> workerSince = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> subRepairIdle = new Dictionary<Item, double>();
            public readonly Dictionary<(Character, HomeWork), double> refusalSaid = new Dictionary<(Character, HomeWork), double>();
            public int aboardHands;
            public int refusals;
            public bool subRepairs;
            public bool subLeaks;
            public bool subPatients;
            public bool SubRefuelOpen;
            public Character KeepParked;
            public Character KeepYielding;
            public double nextFind;
            public double nextPrune;
            public double crewSeen = double.NegativeInfinity;
            public bool wasJoined;
            public Submarine Station;
            public bool Joined;
            public bool StationLife;
            public bool CrewInStation;
            public bool Recall;
            public bool Supplying;
            public readonly HashSet<Character> supplied = new HashSet<Character>();
        }
    }
}
