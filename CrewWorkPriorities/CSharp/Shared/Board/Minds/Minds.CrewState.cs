using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Minds"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Minds
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 116;
            public readonly Dictionary<(int, WorkKey), DeclineRecord> declineLog = new Dictionary<(int, WorkKey), DeclineRecord>();
            public readonly HashSet<(int, WorkKey)> journalled = new HashSet<(int, WorkKey)>();
            public readonly Dictionary<(int, WorkKey), Pending> pending = new Dictionary<(int, WorkKey), Pending>();
            public bool DryRun;
            public readonly Dictionary<DeclineReason, int> declineCount = new Dictionary<DeclineReason, int>();
            public readonly Dictionary<WorkKey, (double Since, string Label)> declinedOpen = new Dictionary<WorkKey, (double, string)>();
            public int draftedCount;
            public int volunteerCount;
            public int reluctantCount;
            public int takenCount;
            public int endedUntaken;
            public double takenSeconds;
            public (double Seconds, string Label) slowestTaken;
            public readonly Dictionary<int, CoverAsk> covers = new Dictionary<int, CoverAsk>();
            public readonly HashSet<BoardLease> ending = new HashSet<BoardLease>();
            public readonly Dictionary<Character, Mind> minds = new Dictionary<Character, Mind>();
            public readonly HashSet<string> unknownSaid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int traitVersion;
            public float strength;
            public double strengthAt = double.NegativeInfinity;
            public string strengthLine;
            public float RoundStrength = float.NaN;
            public int acks;
            public readonly List<Character> tickBots = new List<Character>();
            public readonly List<Character> tickDown = new List<Character>();
            public readonly HashSet<int> downIds = new HashSet<int>();
            public readonly Dictionary<(int, int), double> lastHit = new Dictionary<(int, int), double>();
            public readonly Dictionary<WorkKey, double> allDeclinedSince = new Dictionary<WorkKey, double>();
            public readonly Dictionary<WorkKey, double> heldAt = new Dictionary<WorkKey, double>();
            public (string Label, double Seconds) WorstAllDeclined;
            public readonly Dictionary<(int, MindAct, WorkKey), double> voiced = new Dictionary<(int, MindAct, WorkKey), double>();
            public readonly Dictionary<int, double> declineSaid = new Dictionary<int, double>();
        }
    }
}
