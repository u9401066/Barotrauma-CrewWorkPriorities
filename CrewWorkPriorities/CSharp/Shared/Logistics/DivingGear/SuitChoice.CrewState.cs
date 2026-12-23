using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SuitChoice"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SuitChoice
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 195;
            public readonly Dictionary<Character, (Item Item, double At)> commits = new Dictionary<Character, (Item, double)>();
            public readonly Dictionary<Character, Item> noted = new Dictionary<Character, Item>();
            public readonly HashSet<Item> keptForPlayers = new HashSet<Item>();
            public double keptAt = double.NegativeInfinity;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 196;
            public readonly ConditionalWeakTable<AIObjectiveGetItem, object> wrapped = new ConditionalWeakTable<AIObjectiveGetItem, object>();
        }
    }
}
