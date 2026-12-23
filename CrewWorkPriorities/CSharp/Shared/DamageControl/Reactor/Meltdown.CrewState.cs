using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Meltdown"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Meltdown
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 115;
            public readonly Dictionary<ItemPrefab, float> blasts = new Dictionary<ItemPrefab, float>();
            public readonly HashSet<Hull> trapped = new HashSet<Hull>();
            public readonly Dictionary<Hull, bool> burns = new Dictionary<Hull, bool>();
            public double burnsAt = double.NegativeInfinity;
            public readonly Dictionary<Item, Run> runs = new Dictionary<Item, Run>();
            public readonly Dictionary<Character, AIObjectiveLeaveBlast> escapes = new Dictionary<Character, AIObjectiveLeaveBlast>();
            public double nextUpdate;
            public int evacuations;
            public int warnings;
            public int doomed;
            public int trappedStarts;
        }
    }
}
