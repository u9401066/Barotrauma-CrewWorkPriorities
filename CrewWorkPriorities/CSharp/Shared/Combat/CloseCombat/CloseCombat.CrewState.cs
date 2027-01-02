using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Voronoi2;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="CloseCombat"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class CloseCombat
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 31;
            public readonly Dictionary<Character, LaneMove> laneMoves = new Dictionary<Character, LaneMove>();
            public readonly Dictionary<int, PostCall> postCalls = new Dictionary<int, PostCall>();
            public readonly List<int> expiredCalls = new List<int>();
            public readonly Dictionary<Character, Burst> bursts = new Dictionary<Character, Burst>();
            public readonly Dictionary<Character, float> lastChance = new Dictionary<Character, float>();
            public readonly Dictionary<Character, double> disciplineLog = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (double Time, Character Enemy, string Result)> lineCache = new Dictionary<Character, (double Time, Character Enemy, string Result)>();
            public Character firing;
            public double firingAt;
            public Character firingEnemy;
            public readonly Dictionary<Character, double> gateLog = new Dictionary<Character, double>();
            public readonly Dictionary<Character, LaneMemo> laneMemo = new Dictionary<Character, LaneMemo>();
            public bool firingFromMemo;
            public readonly Dictionary<(Character, Rule), double> coordLog = new Dictionary<(Character, Rule), double>();
            public readonly Dictionary<Character, Dictionary<Character, double>> shooters = new Dictionary<Character, Dictionary<Character, double>>();
            public readonly Dictionary<Character, (double At, Hull A, Hull B, int Count)> crowdCache = new Dictionary<Character, (double, Hull, Hull, int)>();
            public readonly Dictionary<Character, double> shooterLog = new Dictionary<Character, double>();
            public readonly List<(Character Shooter, Character Enemy, double At, Vector2 From, Character Tangled)> shots = new List<(Character, Character, double, Vector2, Character)>();
            public readonly Dictionary<(Character N, Character E), Latch> aside = new Dictionary<(Character, Character), Latch>();
            public readonly Dictionary<(Character, Character), double> reLatch = new Dictionary<(Character, Character), double>();
            public readonly Dictionary<(Character, Character), double> noMeleeAt = new Dictionary<(Character, Character), double>();
            public double nextAside;
            public readonly Dictionary<Character, Dictionary<Character, double>> slots = new Dictionary<Character, Dictionary<Character, double>>();
            public readonly Dictionary<Character, double> lastLog = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> lastWarn = new Dictionary<Character, double>();
            public readonly Dictionary<ItemPrefab, float> blastRadius = new Dictionary<ItemPrefab, float>();
            public readonly Dictionary<Character, (double Since, double Last)> blocked = new Dictionary<Character, (double Since, double Last)>();
            public readonly Dictionary<Character, (double Since, double Last)> lineBlocked = new Dictionary<Character, (double Since, double Last)>();
            public readonly Dictionary<Character, double> lineLog = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> rockLog = new Dictionary<Item, double>();
        }
    }
}
