using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Teamwork"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Teamwork
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 208;
            public readonly Dictionary<Character, double> ashoreNoted = new Dictionary<Character, double>();
            public readonly Dictionary<Character, SupplyJob> supplyBoard = new Dictionary<Character, SupplyJob>();
            public readonly List<Character> supplyGone = new List<Character>();
            public RepairVisit playerRepair;
            public readonly List<BoardLease> repairHolds = new List<BoardLease>();
            public bool? helpSwitch;
            public Kind claimKind;
            public readonly Dictionary<string, HelpNeed> helpNeeds = new Dictionary<string, HelpNeed>();
            public readonly HashSet<Character> busyRunnerSaid = new HashSet<Character>();
            public readonly List<BoardLease> runnerLeases = new List<BoardLease>();
            public readonly Dictionary<int, (WorkOffer Offer, Character Helper)> carries = new Dictionary<int, (WorkOffer, Character)>();
            public double carryPassAt = double.NaN;
            public readonly System.Collections.Generic.Dictionary<string, double> batteryAsked = new System.Collections.Generic.Dictionary<string, double>();
            public readonly List<Job> jobs = new List<Job>();
            public readonly Dictionary<string, double> cooldown = new Dictionary<string, double>();
            public readonly int[] done = new int[KindNames.Length];
            public readonly int[] failed = new int[KindNames.Length];
            public int clearRequests;
            public readonly Dictionary<Item, (Character To, double At)> delivered = new Dictionary<Item, (Character, double)>();
            public double nextUpdate;
        }
    }
}
