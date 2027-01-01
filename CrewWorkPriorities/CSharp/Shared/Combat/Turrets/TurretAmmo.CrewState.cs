using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="TurretAmmo"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class TurretAmmo
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 214;
            public bool combat, preparing;
            public double nextRelay, relayUntil;
            public Gunnery.Gun pending;
            public readonly Dictionary<Item, (BoardJob Job, string Label)> turretJobs = new Dictionary<Item, (BoardJob, string)>();
            public readonly HashSet<string> toldEmpty = new HashSet<string>();
            public readonly Dictionary<Item, State> states = new Dictionary<Item, State>();
            public readonly Dictionary<Character, double> retries = new Dictionary<Character, double>();
            public readonly Dictionary<Identifier, (int fresh, int any)> spareCache = new Dictionary<Identifier, (int fresh, int any)>();
            public readonly HashSet<Item> loaders = new HashSet<Item>();
            public readonly HashSet<string> notes = new HashSet<string>();
        }
    }
}
