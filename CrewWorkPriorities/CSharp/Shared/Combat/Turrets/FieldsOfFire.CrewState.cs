using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FieldsOfFire"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FieldsOfFire
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 63;
            public readonly Dictionary<Item, GunProfile> profiles = new Dictionary<Item, GunProfile>();
            public readonly List<Field> fields = new List<Field>();
            public readonly Dictionary<Item, double> noPowerSince = new Dictionary<Item, double>();
            public readonly Dictionary<Character, Request> requests = new Dictionary<Character, Request>();
            public double nextRefresh;
        }
    }
}
