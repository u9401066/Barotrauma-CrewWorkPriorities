using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HomeLoop"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HomeLoop
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 85;
            public readonly Dictionary<Character, Spin> spins = new Dictionary<Character, Spin>();
            public readonly Dictionary<Character, double> idleSince = new Dictionary<Character, double>();
            public double emptySince = double.NaN;
            public double restSaidAt = double.NegativeInfinity;
            public Hull dockRoom;
            public double dockRoomAt = double.NegativeInfinity;
            public readonly Dictionary<string, List<Hull>> profileRooms = new Dictionary<string, List<Hull>>();
            public int RestPeriods;
            public int RestLines;
            public int LinesThisPeriod;
            public double ShortestLineGap = double.PositiveInfinity;
            public double nextStep;
            public double dockedAt = double.NaN;
            public double busyAt = double.NegativeInfinity;
            public string busyWhy = "";
            public HomeMode Mode = HomeMode.Away;
            public HomeMode Stay = HomeMode.Away;
            public bool Resting;
            public int StayNumber;
            public double ModeAt = double.NegativeInfinity;
            public double SteppedAt = double.NegativeInfinity;
        }
    }
}
