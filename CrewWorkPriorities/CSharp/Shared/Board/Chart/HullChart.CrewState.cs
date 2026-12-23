using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HullChart"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HullChart
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 88;
            public readonly Dictionary<Hull, int> freedKeys = new Dictionary<Hull, int>();
            public readonly Dictionary<int, Hull> freedHulls = new Dictionary<int, Hull>();
            public bool clashSaid;
            public int FreedRooms;
            public HullGraph graph = HullGraph.Empty;
            public readonly HashSet<int> known = new HashSet<int>();
            public readonly List<Submarine> subs = new List<Submarine>();
            public int builtSignature;
            public int builtSoft;
            public int seenSoft;
            public double softSince = double.NaN;
            public double lastBuild = double.NegativeInfinity;
            public int version;
            public bool announced;
            public bool broken;
            public int Structure;
            public int dockedSignature;
        }
    }
}
