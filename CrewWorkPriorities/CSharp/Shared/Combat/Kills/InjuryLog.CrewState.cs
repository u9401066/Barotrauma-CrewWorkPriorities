using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="InjuryLog"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class InjuryLog
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 96;
            public Character directVictim;
            public Character directAttacker;
            public double directAt = double.NegativeInfinity;
            public Attack current;
            public Character currentVictim;
            public Character currentAttacker;
            public readonly Dictionary<(Character, Character, string), Tally> tallies = new Dictionary<(Character, Character, string), Tally>();
            public readonly List<(Character Shooter, Character Victim, double At)> friendly = new List<(Character, Character, double)>();
            public int logged;
            public readonly Dictionary<Character, (Character By, string Who, string Weapon, bool Friendly, double At)> lastBy = new Dictionary<Character, (Character, string, string, bool, double)>();
            public readonly Dictionary<Character, (Character By, double At)> hostileHit = new Dictionary<Character, (Character, double)>();
            public readonly Dictionary<(Character Victim, Character By), (double At, bool Melee)> hitFrom = new Dictionary<(Character, Character), (double, bool)>();
            public readonly List<(Character By, Character Victim, double At, bool Melee)> crewHits = new List<(Character, Character, double, bool)>();
            public readonly Dictionary<Character, (Character By, double At, float Metres)> lastCrewHit = new Dictionary<Character, (Character, double, float)>();
            public int FriendlyHits;
            public int GuestHits;
        }
    }
}
