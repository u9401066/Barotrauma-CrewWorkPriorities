using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="IdleWatch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class IdleWatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 92;
            public double nextLook;
            public double lastLook = GameClock.Now;
            public double total;
            public double idle;
            public double purpose;
            public double open;
            public double nothing;
            public readonly Dictionary<string, double> purposes = new Dictionary<string, double>();
            public readonly Dictionary<string, double> reasons = new Dictionary<string, double>();
            public readonly Dictionary<string, double> tasks = new Dictionary<string, double>();
            public readonly List<FeedEntry> undone = new List<FeedEntry>();
            public readonly Dictionary<Character, (double Since, double Said)> beside = new Dictionary<Character, (double, double)>();
        }
    }
}
