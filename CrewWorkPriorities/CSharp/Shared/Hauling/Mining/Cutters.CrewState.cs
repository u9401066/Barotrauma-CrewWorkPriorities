using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Cutters"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Cutters
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 35;
            public readonly Dictionary<ItemPrefab, float> drains = new Dictionary<ItemPrefab, float>();
            public readonly Dictionary<ItemPrefab, (bool Found, double Until)> aboard = new Dictionary<ItemPrefab, (bool, double)>();
        }
    }
}
