using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SubWatch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SubWatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 194;
            public Character yieldFor;
            public double lastGrantAt = double.NegativeInfinity;
            public double prevGrantAt = double.NegativeInfinity;
            public Character lastHolder;
            public BoardLease absentSaid;
            public int Rebinds;
            public BoardLease current;
            public Hull post;
            public double postAt = double.NegativeInfinity;
            public int Fit;
            public bool Wanted;
            public double MissingSince = double.NaN;
            public int Grants;
            public bool noPostSaid;
        }
    }
}
