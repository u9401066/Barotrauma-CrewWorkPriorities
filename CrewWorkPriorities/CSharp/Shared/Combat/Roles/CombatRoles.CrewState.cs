using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="CombatRoles"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class CombatRoles
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 33;
            public readonly Dictionary<Character, (double At, bool Yes, string Why)> frontLine = new Dictionary<Character, (double, bool, string)>();
            public readonly Dictionary<Character, (double At, bool Yes)> armed = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<Character, (double At, List<Character> Who)> engagers = new Dictionary<Character, (double, List<Character>)>();
            public readonly Dictionary<(Character, Character), (double At, bool Sees)> sight = new Dictionary<(Character, Character), (double, bool)>();
            public (double At, Character Who) security = (double.NegativeInfinity, null);
            public (double At, int Rank) lowestRank = (double.NegativeInfinity, int.MaxValue);
        }
    }
}
