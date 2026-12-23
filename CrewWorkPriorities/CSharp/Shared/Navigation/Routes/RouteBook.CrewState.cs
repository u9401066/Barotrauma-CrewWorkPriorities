using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="RouteBook"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class RouteBook
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 165;
            public readonly List<Spot> spots = new List<Spot>();
            public bool unreadable;
            public readonly List<Stretch> stretches = new List<Stretch>();
            public readonly Dictionary<EntityPair, float> costs = new Dictionary<EntityPair, float>();
            public bool resolved;
            public bool dirty;
            public bool read;
            public readonly HashSet<string> aged = new HashSet<string>();
            public int stripped;
            public int saving;
            public readonly List<Stretch> off = new List<Stretch>();
        }
    }
}
