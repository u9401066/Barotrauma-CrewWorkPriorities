using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Journal"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Journal
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 100;
            public readonly Dictionary<Character, (string What, string Why, double At)> lastEvent = new Dictionary<Character, (string, string, double)>();
            public readonly Dictionary<Character, List<(string Label, string Reason, double At)>> declines = new Dictionary<Character, List<(string, string, double)>>();
            public readonly Queue<string> ring = new Queue<string>();
            public readonly Dictionary<string, double> printed = new Dictionary<string, double>();
            public readonly HashSet<string> problems = new HashSet<string>();
        }
    }
}
