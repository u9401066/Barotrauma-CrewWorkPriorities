using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Escort"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Escort
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 55;
            public readonly Dictionary<Character, Sortie> sorties = new Dictionary<Character, Sortie>();
            public readonly List<(Sortie Hand, int Rank)> waterHands = new List<(Sortie, int)>();
            public readonly List<BoardLease> escortLeases = new List<BoardLease>();
            public readonly Dictionary<Character, int> outstanding = new Dictionary<Character, int>();
            public readonly List<Character> offRoll = new List<Character>();
            public readonly HashSet<(Character Bot, Character Charge)> declined = new HashSet<(Character, Character)>();
            public readonly Dictionary<Character, double> nextSend = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> noneNoted = new Dictionary<Character, double>();
            public readonly List<Character> partyFoes = new List<Character>();
            public readonly List<Character> parties = new List<Character>();
            public int OwnSends;
            public double LastSendAt = double.NaN;
            public int GapSends;
            public readonly Dictionary<int, SortieCall> sortieCalls = new Dictionary<int, SortieCall>();
            public readonly Dictionary<Item, (Character Charge, double Time)> dropped = new Dictionary<Item, (Character, double)>();
            public readonly Dictionary<Item, double> looseSince = new Dictionary<Item, double>();
            public readonly Dictionary<Item, Character> claims = new Dictionary<Item, Character>();
            public readonly Dictionary<Character, double> downedSince = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> treatGaveUp = new Dictionary<Character, double>();
            public readonly List<Item> resources = new List<Item>();
            public double nextUpdate;
            public double nextResourceScan;
            public bool anyOut;
            public readonly Dictionary<Character, (Character Hand, double At)> treatedAt = new Dictionary<Character, (Character, double)>();
        }
    }
}
