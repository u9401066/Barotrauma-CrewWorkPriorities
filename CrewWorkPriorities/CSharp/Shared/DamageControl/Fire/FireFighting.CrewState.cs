using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FireFighting"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FireFighting
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 65;
            public readonly Dictionary<Hull, BlockTally> tallies = new Dictionary<Hull, BlockTally>();
            public readonly Dictionary<(Character, Hull), Appraisal> cellCache = new Dictionary<(Character, Hull), Appraisal>();
            public long cellSecond = -1;
            public readonly Dictionary<BoardLease, double> actingAt = new Dictionary<BoardLease, double>();
            public readonly List<BoardLease> actingGone = new List<BoardLease>();
            public readonly HashSet<int> announced = new HashSet<int>();
            public int granted;
            public int secondHands;
            public int thirdHands;
            public int leftFire;
            public int noGearEnds;
            public bool? fireLatch;
            public readonly Dictionary<WorkKey, Hull> offered = new Dictionary<WorkKey, Hull>();
            public readonly HashSet<WorkKey> offeredNow = new HashSet<WorkKey>();
            public readonly Dictionary<Hull, string> offerLabels = new Dictionary<Hull, string>();
            public readonly Dictionary<Hull, FireReading> readings = new Dictionary<Hull, FireReading>();
            public FirePlan[] plans = new FirePlan[8];
            public readonly List<Character> pool = new List<Character>();
            public readonly Dictionary<int, double> unheldSince = new Dictionary<int, double>();
            public readonly HashSet<int> deadLettered = new HashSet<int>();
            public readonly HashSet<Hull> wasAlight = new HashSet<Hull>();
            public readonly HashSet<Hull> alightNow = new HashSet<Hull>();
            public readonly List<int> coldKeys = new List<int>();
            public readonly Dictionary<Hull, int> teamSignature = new Dictionary<Hull, int>();
            public readonly Dictionary<Hull, double> noHandsSince = new Dictionary<Hull, double>();
            public readonly Dictionary<string, int> deadReasons = new Dictionary<string, int>();
            public int fires;
            public int unstaffed;
            public int claimsWhileBoard;
            public readonly Dictionary<Hull, (float Seconds, string What)> clocks = new Dictionary<Hull, (float, string)>();
            public readonly Dictionary<Hull, double> clockNoted = new Dictionary<Hull, double>();
            public readonly Dictionary<Hull, List<(Item Item, FireReach Reach)>> hazards = new Dictionary<Hull, List<(Item, FireReach)>>();
            public double hazardsAt = double.NegativeInfinity;
            public readonly ClaimBook book = new ClaimBook(WorkKind.FireTeam, Dropped) { DropsRefused = () => CountsLeases }; // R36 kept fireboard 2.22.10
            public readonly Dictionary<Character, WorkOffer> offers = new Dictionary<Character, WorkOffer>();
            public readonly Dictionary<Character, double> lost = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> yielding = new Dictionary<Character, double>();
            public long extinguishersAt = -1;
            public int extinguishersWorking;
            public readonly List<Hull> burning = new List<Hull>();
            public readonly HashSet<Character> assigned = new HashSet<Character>();
            public readonly Dictionary<Hull, int> teams = new Dictionary<Hull, int>();
            public double lastFireTime = double.NegativeInfinity;
            public bool wasBurning;
            public bool teamComplete;
            public bool healthyCandidate;
            public bool subFire;
            public bool stationFire;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 66;
            public readonly ConditionalWeakTable<AIObjective, object> tuned = new ConditionalWeakTable<AIObjective, object>();
        }
    }
}
