using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Hazards"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Hazards
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 80;
            public readonly Dictionary<ItemPrefab, SourceKind> sourceKinds = new Dictionary<ItemPrefab, SourceKind>();
            public readonly List<(Item Item, SourceKind Kind)> sources = new List<(Item, SourceKind)>();
            public readonly HashSet<Item> knownSources = new HashSet<Item>();
            public readonly Dictionary<(Character, Identifier), float> doses = new Dictionary<(Character, Identifier), float>();
            public readonly Dictionary<string, string> aboardSaid = new Dictionary<string, string>();
            public readonly Dictionary<(Character, Identifier), int> streaks = new Dictionary<(Character, Identifier), int>();
            public double nextSourceList;
            public int sourcesFound;
            public int tripsDropped;
            public int left;
            public readonly Dictionary<Item, SourceKind> testSources = new Dictionary<Item, SourceKind>();
            public readonly HashSet<Item> sourceItems = new HashSet<Item>();
            public readonly List<Hazard> hazards = new List<Hazard>();
            public readonly List<Hazard> remembered = new List<Hazard>();
            public readonly Dictionary<Submarine, SiteItems> items = new Dictionary<Submarine, SiteItems>();
            public readonly Dictionary<Character, Wait> waits = new Dictionary<Character, Wait>();
            public readonly Dictionary<Character, Dictionary<Identifier, float>> wounds = new Dictionary<Character, Dictionary<Identifier, float>>();
            public readonly Dictionary<string, double> called = new Dictionary<string, double>();
            public readonly Dictionary<Character, double> depthCalled = new Dictionary<Character, double>();
            public double nextScan;
            public int found;
            public int holds;
            public int escapes;
        }
    }
}
