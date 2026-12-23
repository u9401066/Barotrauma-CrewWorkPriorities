using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SubAlert"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SubAlert
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 193;
            public readonly Dictionary<(StockKind Kind, int Site), double> airSeen = new Dictionary<(StockKind, int), double>();
            public readonly HashSet<(StockKind Kind, int Site)> airNoted = new HashSet<(StockKind, int)>();
            public readonly HashSet<(StockKind Kind, int Site)> airRadioed = new HashSet<(StockKind, int)>();
            public readonly Dictionary<(StockKind Kind, int Site), double> airRetry = new Dictionary<(StockKind, int), double>();
            public readonly List<AirItem> airItems = new List<AirItem>();
            public readonly Dictionary<int, Watched> airWatched = new Dictionary<int, Watched>();
            public readonly List<Listener> listeners = new List<Listener>();
            public readonly List<(Character Player, bool AboutSub)> calmed = new List<(Character, bool)>();
            public readonly Dictionary<string, double> toldNoted = new Dictionary<string, double>();
            public readonly Dictionary<Character, Said> said = new Dictionary<Character, Said>();
            public readonly Dictionary<Character, double> promised = new Dictionary<Character, double>();
            public double nextUpdate;
            public int StableHeld;
            public int HoldingBroken;
        }
    }
}
