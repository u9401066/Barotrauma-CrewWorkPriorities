using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Casualty"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Casualty
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 27;
            public readonly Dictionary<Character, double> seekPublished = new Dictionary<Character, double>();
            public Character observing;
            public Character observingHand;
            public string observingWhy;
            public HazardSignals observed;
            public readonly Dictionary<int, Character> runners = new Dictionary<int, Character>();
            public readonly Dictionary<int, double> steppedAt = new Dictionary<int, double>();
            public readonly HashSet<int> blocked = new HashSet<int>();
            public readonly Dictionary<int, (double At, float Vitality)> settled = new Dictionary<int, (double, float)>();
            public int Flips;
            public string FlipSample = "";
            public readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
            public readonly HashSet<Character> lightDuty = new HashSet<Character>();
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 28;
            public Tracked<CasualtyState, CasualtyEvent> tracker;
            public float trackerSettle = float.NaN;
        }
    }
}
