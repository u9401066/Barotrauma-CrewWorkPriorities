using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Husks"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Husks
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 90;
            public bool cureDue;
            public bool cureWaiting;
            public BoardJob cureJob;
            public List<ItemPrefab> allCures;
            public List<ItemPrefab> cures;
            public int curesVersion = -1;
            public long bannedCures;
            public double nextUpdate;
            public double nextStock;
            public double nextCraft;
            public double lastThreat = double.NegativeInfinity;
            public double lastMissing = double.NegativeInfinity;
            public bool briefed;
            public readonly Dictionary<Character, DownState> down = new Dictionary<Character, DownState>();
            public readonly Dictionary<Character, double> lastDownCall = new Dictionary<Character, double>();
            public readonly Dictionary<Character, InfectionState> infected = new Dictionary<Character, InfectionState>();
            public readonly HashSet<Character> needsCure = new HashSet<Character>();
            public readonly Dictionary<Character, (double Time, bool Value)> guns = new Dictionary<Character, (double, bool)>();
            public List<AfflictionPrefabHusk> huskAfflictions;
            public HashSet<ItemPrefab> relevant;
            public int cureAboard;
            public int cureReachable;
            public int antibiotics;
            public Job job;
            public Running running;
            public Fetch fetch;
        }
    }
}
