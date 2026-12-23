using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Extinguishers"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Extinguishers
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 59;
            public readonly Due due = new Due();
            public readonly Dictionary<Item, BoardJob> bracketJobs = new Dictionary<Item, BoardJob>();
            public readonly List<Item> fetchable = new List<Item>();
            public long fetchSecond = -1;
            public readonly Dictionary<(Character, Hull), float> fetchCache = new Dictionary<(Character, Hull), float>();
            public Job job;
            public readonly Dictionary<Item, double> skip = new Dictionary<Item, double>();
            public double nextUpdate;
            public double reportAt = double.PositiveInfinity;
            public bool wasBurning;
            public int filled;
            public int failed;
            public readonly List<Item> watched = new List<Item>();
            public readonly Dictionary<Item, BracketWatch> bracketWatch = new Dictionary<Item, BracketWatch>();
            public readonly Dictionary<Hull, double> fireRooms = new Dictionary<Hull, double>();
            public double watchedUntil;
        }
    }
}
