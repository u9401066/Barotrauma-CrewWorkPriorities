using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FiringLanes"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FiringLanes
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 68;
            public readonly Dictionary<Character, double> replanned = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> laneNoted = new Dictionary<Character, double>();
            public readonly Dictionary<Turret, Hold> holdCache = new Dictionary<Turret, Hold>();
            public readonly Dictionary<Character, double> told = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> holdNoted = new Dictionary<Item, double>();
            public readonly Dictionary<Turret, double> lastHeld = new Dictionary<Turret, double>();
            public readonly Dictionary<Character, double> shooed = new Dictionary<Character, double>();
            public int heldPlayer;
            public int heldBot;
            public readonly Dictionary<Turret, (double At, Character Near, float Along)> gateCache = new Dictionary<Turret, (double, Character, float)>();
            public readonly List<Lane> lanes = new List<Lane>();
            public readonly List<Turret> turrets = new List<Turret>();
            public double lanesAt = double.NegativeInfinity;
            public long laneSet;
            public double turretsAt = double.NegativeInfinity;
        }
    }
}
