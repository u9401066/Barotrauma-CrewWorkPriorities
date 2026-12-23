using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="AmmoStock"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class AmmoStock
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 4;
            public readonly Dictionary<BoardLease, Item> picked = new Dictionary<BoardLease, Item>();
            public Character granted;
            public BoardLease grantLease;
            public double keeperIdleUntil;
            public bool probing;
            public readonly List<Character> keeperAsk = new List<Character>();
            public readonly HashSet<Character> keeperCant = new HashSet<Character>();
            public Character keeperCan;
            public double keeperFoundAt;
            public double keeperMake;
            public BoardJob keeperJob;
            public string ShortageText;
            public int TurretRows;
            public readonly HashSet<Item> made = new HashSet<Item>();
            public readonly HashSet<Item> waiting = new HashSet<Item>();
            public readonly List<Kind> kinds = new List<Kind>();
            public readonly HashSet<Item> loaderItems = new HashSet<Item>();
            public readonly List<Item> empties = new List<Item>();
            public readonly Dictionary<Item, double> cooldown = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> seen = new Dictionary<Item, double>();
            public readonly Dictionary<Identifier, bool> takesBoxes = new Dictionary<Identifier, bool>();
            public Job job;
            public Running running;
            public double nextUpdate;
            public double nextMake;
            public double lastLedgerAt;
            public double lastShortNote = double.NegativeInfinity;
            public string lastLedger;
            public bool outpostNoted;
            public double placeLook;
        }
    }
}
