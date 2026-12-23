using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Purchase"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Purchase
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 145;
            public readonly PlayerQuestion question = new PlayerQuestion();
            public List<PurchaseLine> asked = new List<PurchaseLine>();
            public readonly Dictionary<object, double> sent = new Dictionary<object, double>();
            public readonly HashSet<Character> refused = new HashSet<Character>();
            public int spent;
            public bool declined;
        }
    }
}
