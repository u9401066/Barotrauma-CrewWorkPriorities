using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Departure"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Departure
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 39;
            public double recallAt;
            public readonly HashSet<Item> leftTried = new HashSet<Item>();
            public readonly Dictionary<Character, (string What, bool Rescue)> staying = new Dictionary<Character, (string, bool)>();
            public readonly HashSet<Item> alongTried = new HashSet<Item>();
            public readonly HashSet<Item> leftCounted = new HashSet<Item>();
            public readonly HashSet<Item> leftStuck = new HashSet<Item>();
            public int recalls;
            public int leftBehind;
            public int takenAlong;
            public double helmSince = double.NaN;
            public double noHelmSince = double.NaN;
            public double recallEndedAt = double.NegativeInfinity;
            public Submarine port;
            public string portName = "";
            public int readyWithoutHelm;
            public bool boardOffSaid;
            public bool missingSaid;
            public bool leftSaid;
            public int back;
            public int missing;
            public int downed;
            public int hurt;
            public int ordered;
            public int unreachable;
            public int danger;
            public int saving;
            public int busy;
            public int onTheWay;
            public int players;
            public int unknown;
            public int left;
            public int unknownReachable;
            public readonly StringBuilder logged = new StringBuilder();
            public readonly StringBuilder spoken = new StringBuilder();
            public readonly HashSet<(Character Who, bool Down)> pilotHeard = new HashSet<(Character, bool)>();
            public readonly List<Character> outside = new List<Character>();
            public readonly HashSet<Character> outsideSet = new HashSet<Character>();
            public readonly HashSet<Character> recalled = new HashSet<Character>();
            public readonly Dictionary<Character, BoardJob> recallJobs = new Dictionary<Character, BoardJob>();
            public readonly Dictionary<Character, (EndCause Cause, string Why)> recallEnds = new Dictionary<Character, (EndCause, string)>();
            public readonly Dictionary<Character, string> noWay = new Dictionary<Character, string>();
            public readonly Dictionary<Character, BoardLease> walking = new Dictionary<Character, BoardLease>();
            public int grantedOrdered;
            public readonly HashSet<Character> reachable = new HashSet<Character>();
            public List<string> checkedStop;
            public List<string> checkedNotice;
            public bool checkedPort;
            public double checkedAt = double.NegativeInfinity;
            public double nextUpdate;
            public double lastReport = double.NegativeInfinity;
            public int reports;
            public bool wasPort;
            public bool clean;
            public string lastText;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 40;
            public Tracked<DepartureState, DepartureEvent> machine;
            public float machineWait = float.NaN;
        }
    }
}
