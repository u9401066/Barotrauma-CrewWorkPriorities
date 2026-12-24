using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Roster"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Roster
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 161;
            public readonly Dictionary<(WorkClass, WorkKey, WorkKind, FreeFlags, FreeClaims, int, float), (double At, List<Character> Bots)> alternatives = new Dictionary<(WorkClass, WorkKey, WorkKind, FreeFlags, FreeClaims, int, float), (double, List<Character>)>();
            public readonly List<MemberRow> rows = new List<MemberRow>();
            public readonly List<Character> bots = new List<Character>();
            public readonly List<Character> players = new List<Character>();
            public readonly Dictionary<Character, Held> held = new Dictionary<Character, Held>();
            public readonly List<Character> scanAlternatives = new List<Character>();
            public readonly List<Character> scanUntethered = new List<Character>();
            public double refreshedAt = double.NegativeInfinity;
            public int handsCached;
        }
    }
}
