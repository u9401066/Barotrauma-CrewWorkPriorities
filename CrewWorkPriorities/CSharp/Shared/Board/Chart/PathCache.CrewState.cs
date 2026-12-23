using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PathCache"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PathCache
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 134;
            public PathFinder finder;
            public readonly Dictionary<int, WayPoint> anchors = new Dictionary<int, WayPoint>();
            public long cursor;
            public int structure;
            public double frameAt = double.NaN;
            public int frameSearches;
            public long frameTicks;
            public readonly Dictionary<(int, int, byte), int> misses = new Dictionary<(int, int, byte), int>();
            public double nextAudit;
            public int auditAt;
            public int Dropped;
            public int Compared;
            public bool Querying;
            public readonly Dictionary<(int, int, byte), Route> routes = new Dictionary<(int, int, byte), Route>();
            public readonly LinkedList<(int, int, byte)> urgent = new LinkedList<(int, int, byte)>();
            public readonly LinkedList<(int, int, byte)> normal = new LinkedList<(int, int, byte)>();
            public readonly HashSet<(int, int, byte)> queued = new HashSet<(int, int, byte)>();
            public readonly Dictionary<int, (double At, byte Class, float Walk, float Run)> travellers = new Dictionary<int, (double, byte, float, float)>();
            public int queries;
            public int hits;
            public int searches;
            public int unreachable;
            public int failed;
            public double searchMs;
            public double maxSearchMs;
        }
    }
}
