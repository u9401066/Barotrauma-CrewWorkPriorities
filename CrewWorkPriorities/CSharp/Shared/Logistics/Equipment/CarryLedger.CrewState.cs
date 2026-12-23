using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="CarryLedger"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class CarryLedger
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 25;
            public readonly Dictionary<Item, double> logged = new Dictionary<Item, double>();
            public readonly Dictionary<Character, double> nextSummary = new Dictionary<Character, double>();
            public int returned;
            public int shadowed;
            public double nextPrune;
            public readonly Dictionary<Character, double> nextTick = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> unequippedSince = new Dictionary<Item, double>();
            public readonly Dictionary<(Character, ItemPrefab), double> freeLogged = new Dictionary<(Character, ItemPrefab), double>();
            public int trimmed;
            public int freed;
            public readonly HashSet<Item> trimLogged = new HashSet<Item>();
            public int recorded;
            public int claimed;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 26;
            public readonly Dictionary<Item, Entry> entries = new Dictionary<Item, Entry>();
        }
    }
}
