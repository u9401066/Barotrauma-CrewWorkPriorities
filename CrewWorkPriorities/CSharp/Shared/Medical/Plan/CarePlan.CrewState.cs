using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="CarePlan"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class CarePlan
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 24;
            public readonly Dictionary<int, string> carrySources = new Dictionary<int, string>();
            public readonly Dictionary<int, double> taskEnded = new Dictionary<int, double>();
            public int CarrySourceFlips;
            public string CarrySourceSample = "";
            public readonly Dictionary<int, BoardJob> followJobs = new Dictionary<int, BoardJob>();
            public readonly Dictionary<int, double> followEnded = new Dictionary<int, double>();
            public readonly Dictionary<int, (bool Takes, double At)> vanillaTakes = new Dictionary<int, (bool, double)>();
            public readonly Dictionary<int, (string Then, long Print)> visited = new Dictionary<int, (string, long)>();
            public int FollowUps;
            public int FollowUpsDone;
            public readonly HashSet<int> published = new HashSet<int>();
            public readonly HashSet<int> reached = new HashSet<int>();
            public readonly Dictionary<Identifier, Facts> facts = new Dictionary<Identifier, Facts>();
            public int ntVanilla = -1;
            public readonly Dictionary<int, Plan> plans = new Dictionary<int, Plan>();
            public readonly Stack<Plan> pool = new Stack<Plan>();
            public readonly HashSet<int> seen = new HashSet<int>();
            public readonly HashSet<int> roundPatients = new HashSet<int>();
            public readonly Dictionary<string, int> reasons = new Dictionary<string, int>();
            public int PatientCount;
            public int Plans;
            public int DeadLetters;
            public string TopReason = "";
        }
    }
}
