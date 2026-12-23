using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="TurretFirst"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class TurretFirst
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 215;
            public readonly List<Firing> firing = new List<Firing>();
            public readonly Dictionary<Turret, Pick> picks = new Dictionary<Turret, Pick>();
            public readonly HashSet<(int, int)> said = new HashSet<(int, int)>();
            public double refreshedAt = double.NegativeInfinity;
            public int Pairings;
            public readonly Dictionary<(int, int), (double At, bool Faces)> facing = new Dictionary<(int, int), (double, bool)>();
        }
    }
}
