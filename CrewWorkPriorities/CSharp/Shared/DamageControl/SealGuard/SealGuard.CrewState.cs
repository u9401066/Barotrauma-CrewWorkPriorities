using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SealGuard"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SealGuard
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 168;
            public RiskRead StartRead = new RiskRead(double.NegativeInfinity, false, false);
            public RiskRead RoomsRead = new RiskRead(double.NegativeInfinity, false, false);
            public bool sinkingSaid;
            public double sinkingQuietSince = double.NaN;
            public readonly HashSet<Hull> vital = new HashSet<Hull>();
            public double vitalAt = double.NegativeInfinity;
            public readonly Dictionary<Hull, Room> rooms = new Dictionary<Hull, Room>();
            public readonly Dictionary<Gap, Room> byGap = new Dictionary<Gap, Room>();
            public readonly Dictionary<Character, Room> allotted = new Dictionary<Character, Room>();
            public readonly Dictionary<Character, (Room Room, double Since, double LiveAt)> watch = new Dictionary<Character, (Room, double, double)>();
            public readonly Dictionary<(Character, Hull), double> refused = new Dictionary<(Character, Hull), double>();
            public readonly Dictionary<(Character, Hull), double> barredSaid = new Dictionary<(Character, Hull), double>();
            public int held;
            public int turnedAway;
            public int released;
        }
    }
}
