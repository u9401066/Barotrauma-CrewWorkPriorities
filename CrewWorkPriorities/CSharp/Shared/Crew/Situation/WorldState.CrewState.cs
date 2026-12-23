using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="WorldState"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class WorldState
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 224;
            public readonly HashSet<Identifier> coveredAll = new HashSet<Identifier>();
            public readonly HashSet<Identifier> coveredSome = new HashSet<Identifier>();
            public readonly HashSet<string> coveredKeys = new HashSet<string>();
            public readonly HashSet<Identifier> coveredNow = new HashSet<Identifier>();
            public double nextRefresh;
            public double lastIntruderTime = double.NegativeInfinity;
            public double lastCombatTime = double.NegativeInfinity;
            public double fightStart = double.NaN;
            public double undockedSince = double.NaN;
            public bool InCombat;
            // Docked and AtOutpost ask the ship and the level, as every look does: the bots re-rank before the round's first look. Not docked,
            // a player still in the station was "out in the water", and the helm was set to hold the sub there.
            public bool Docked = MainSub?.DockedTo.Any() == true;
            public double RoundStart = GameClock.Now;
            public bool AtOutpost = Level.IsLoadedFriendlyOutpost;
            public bool AtHome;
            public bool Boarded;
            public double LastBoardedTime = double.NegativeInfinity;
            public readonly List<Character> intruders = new List<Character>();
            public readonly List<Character> availableMedics = new List<Character>();
            public readonly List<Character> caregivers = new List<Character>();
            public Character ActingMedic;
        }
    }
}
