using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Partners"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Partners
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 131;
            public readonly Dictionary<Character, double> askedAt = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> busyUntil = new Dictionary<Character, double>();
            public readonly Dictionary<Entity, double> askedFor = new Dictionary<Entity, double>();
            public double emptySince = double.NaN;
            public Item emptyGun;
            public readonly Dictionary<Character, Case> cases = new Dictionary<Character, Case>();
            public readonly Dictionary<Character, Scope> scopes = new Dictionary<Character, Scope>();
            public double nextUpdate;
            public readonly List<Character> players = new List<Character>();
        }
    }
}
