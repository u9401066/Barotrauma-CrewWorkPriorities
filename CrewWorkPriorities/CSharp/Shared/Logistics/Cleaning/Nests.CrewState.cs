using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Nests"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Nests
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 120;
            public bool pestsFight;
            public bool othersFight;
            public double fightAt = double.NegativeInfinity;
            public double pestAt = double.NegativeInfinity;
            public readonly List<Item> tools = new List<Item>();
            public readonly List<Item> blasts = new List<Item>();
            public readonly List<Item> found = new List<Item>();
            public double nextTools;
            public readonly List<Item> vents = new List<Item>();
            public readonly List<Nest> nests = new List<Nest>();
            public double nextStep;
            public double nextLayout;
            public int burned;
            public int failed;
            public float flameSeconds;
        }
    }
}
