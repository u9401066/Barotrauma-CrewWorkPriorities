using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="StationDefence"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class StationDefence
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 183;
            public readonly List<Character> fighters = new List<Character>();
            public int armedFighters;
            public float units;
            public double waveSince = double.NaN;
            public bool playerThere;
            public bool crewDown;
            public bool trouble;
            public readonly Dictionary<Character, double> waitedSince = new Dictionary<Character, double>();
            public readonly Dictionary<Character, string> heldWhy = new Dictionary<Character, string>();
            public readonly Dictionary<Character, (double At, float Distance, bool Closing)> approach = new Dictionary<Character, (double, float, bool)>();
            public readonly HashSet<Entity> raisedBy = new HashSet<Entity>();
            public readonly Dictionary<Entity, double> ignored = new Dictionary<Entity, double>();
            public readonly List<(Character Who, float Distance)> outside = new List<(Character, float)>();
            public readonly List<(int Key, IncidentState State)> vessels = new List<(int, IncidentState)>();
            public readonly List<Hull> posts = new List<Hull>();
            public readonly Dictionary<Character, Hull> postOf = new Dictionary<Character, Hull>();
            public readonly Dictionary<Hull, int> people = new Dictionary<Hull, int>();
            public double alarmSince = double.NaN;
            public double defendingSince = double.NaN;
            public bool armedSeen;
            public bool foughtInside;
            public readonly HashSet<Character> dwellersSeen = new HashSet<Character>();
            public readonly HashSet<Character> crewSeen = new HashSet<Character>();
            public int Alerts;
            public double AlertToArmed = -1.0;
            public int DwellersLost;
            public int CrewLost;
            public int withdrawals;
            public bool Withdrawing;
            public double otherwiseSince = double.NaN;
            public readonly Dictionary<Character, BoardJob> walks = new Dictionary<Character, BoardJob>();
            public readonly Dictionary<Character, BoardJob> carries = new Dictionary<Character, BoardJob>();
            public double nextStep;
            public double quietSince = double.NaN;
            public readonly List<Character> intruders = new List<Character>();
            public StationDefenceState State = StationDefenceState.Quiet;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 184;
            public Tracked<StationDefenceState, StationDefenceEvent> machine;
        }
    }
}
