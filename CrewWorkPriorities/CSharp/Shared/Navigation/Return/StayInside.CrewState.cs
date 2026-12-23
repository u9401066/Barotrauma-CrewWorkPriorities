using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StayInside"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StayInside
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 187;
            public readonly HashSet<Character> turnedBack = new HashSet<Character>();
            public bool open;
            public double lastSign = double.NegativeInfinity;
            public double openedAt;
            public double settledShutAt = double.NaN;
            public string why;
            public double nextCheck;
            public int calledIn;
            public readonly HashSet<Character> refused = new HashSet<Character>();
            public readonly HashSet<Character> held = new HashSet<Character>();
            public readonly Dictionary<Character, double> called = new Dictionary<Character, double>();
            public readonly Dictionary<Submarine, List<Item>> turrets = new Dictionary<Submarine, List<Item>>();
            public readonly Dictionary<Character, string> exemptNoted = new Dictionary<Character, string>();
            public int SettledCloses;
            public int ReopenedSoon;
        }
    }
}
