using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="BuddyAid"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class BuddyAid
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 21;
            public readonly Dictionary<Character, AirJob> airBoard = new Dictionary<Character, AirJob>();
            public readonly Dictionary<BoardLease, (Character Key, AIObjective Objective)> buddyGrants = new Dictionary<BoardLease, (Character, AIObjective)>();
            public readonly Dictionary<Character, DoorJob> doorBoard = new Dictionary<Character, DoorJob>();
            public readonly Dictionary<Character, (double At, bool Has)> cutters = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<Character, Job> doorJobs = new Dictionary<Character, Job>();
            public readonly Dictionary<Character, (Door Door, double Time)> requests = new Dictionary<Character, (Door, double)>();
            public readonly Dictionary<Character, double> doorCooldown = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> dragOutSaid = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (int Count, double Since)> dragOutTries = new Dictionary<Character, (int, double)>();
            public readonly Dictionary<Character, (Hull Hull, float Distance, double At)> airTargets = new Dictionary<Character, (Hull, float, double)>();
            public readonly Dictionary<AIObjectiveRescue, Hull> assigned = new Dictionary<AIObjectiveRescue, Hull>();
            public readonly Dictionary<(Character, Hull), int> dragTries = new Dictionary<(Character, Hull), int>();
            public readonly Dictionary<(Character, Hull), double> blockedRooms = new Dictionary<(Character, Hull), double>();
            public readonly Dictionary<Character, double> dragSaid = new Dictionary<Character, double>();
            public int drags;
            public readonly Dictionary<Character, Job> airJobs = new Dictionary<Character, Job>();
            public readonly Dictionary<Character, double> airCooldown = new Dictionary<Character, double>();
        }
    }
}
