using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Upkeep"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Upkeep
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 217;
            public readonly BoardJobs.JobCache<Job> overhaulJobs = new BoardJobs.JobCache<Job>();
            public readonly List<Job> overhaulDue = new List<Job>();
            public int overhaulTargets;
            public readonly Dictionary<Character, Job> overhauls = new Dictionary<Character, Job>();
            public readonly Dictionary<Item, double> overhaulSkip = new Dictionary<Item, double>();
            public double nextOverhaulScan;
            public int overhauled;
            public int overhaulDropped;
            public string lastOverhaul;
            public string overhaulPaused;
            public readonly Dictionary<ItemPrefab, bool> ingredient = new Dictionary<ItemPrefab, bool>();
            public readonly List<Hull> askedFirst = new List<Hull>();
            public double askedAt = double.NegativeInfinity;
            public string askedWhy;
            public readonly Dictionary<Hull, double> visitedAt = new Dictionary<Hull, double>();
            public int FirstVisited;
            public Walk walk;
            public bool roundAshore;
            public readonly Dictionary<Character, double> lastWalked = new Dictionary<Character, double>();
            public readonly HashSet<Hull> walkable = new HashSet<Hull>();
            public double lastRoundStart = GameClock.Now;
            public int rounds;
            public int roomsSeen;
            public int roundFinds;
            public string roundBusy;
            public string lastRoundLine;
            public readonly List<Character> askWalkers = new List<Character>();
            public BoardJob roundJob;
            public bool roundDue;
            public double nextStep;
            public double lastStep = GameClock.Now;
            public readonly HashSet<Hull> seenRooms = new HashSet<Hull>();
            public bool wasDocked;
        }
    }
}
