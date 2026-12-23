using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="RescueGate"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class RescueGate
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 159;
            public readonly Dictionary<(ushort, ushort), bool> allowsCache = new Dictionary<(ushort, ushort), bool>(64);
            public long allowsSecond = long.MinValue;
            public int allowsNoted = -1;
            public int CacheHits;
            public int CacheAsks;
            public bool Quiet;
            public readonly int[] missCounts = new int[(int)Miss.Unreachable + 1];
            public readonly HashSet<(int Patient, Identifier Affliction, Identifier Item, Miss Why)> missSeen = new HashSet<(int, Identifier, Identifier, Miss)>();
            public readonly List<(Item Item, SupplyMiss Why)> explained = new List<(Item, SupplyMiss)>();
            public readonly Dictionary<(Character, Character), double> pauseSince = new Dictionary<(Character, Character), double>();
            public readonly Dictionary<(Character, Character), (double At, bool Can)> cache = new Dictionary<(Character, Character), (double, bool)>();
            public readonly Dictionary<(Character, Character), double> noted = new Dictionary<(Character, Character), double>();
            public int skipped;
            public int waits;
            public int retries;
            public readonly Dictionary<(Character, Character), double> retried = new Dictionary<(Character, Character), double>();
            public readonly Dictionary<Character, (double At, bool Can)> treatable = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<(Character, string), double> notedReason = new Dictionary<(Character, string), double>();
        }
    }
}
