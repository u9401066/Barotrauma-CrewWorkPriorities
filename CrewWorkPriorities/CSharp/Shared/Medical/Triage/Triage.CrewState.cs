using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Triage"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Triage
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 213;
            public Identifier[] bleedingSeen;
            public Identifier[] organSeen;
            public Sign[] rows;
            public readonly Dictionary<Character, (double At, float Extra, double Down)> exposures = new Dictionary<Character, (double, float, double)>();
            public readonly Dictionary<Character, double> needleSeen = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (float Marker, HashSet<Identifier> Signs)> counted = new Dictionary<Character, (float, HashSet<Identifier>)>();
            public readonly Dictionary<(Character, string), (double At, double Left)> lines = new Dictionary<(Character, string), (double, double)>();
            public readonly Dictionary<Character, (double At, Vitals Value, Observation Observed)> vitals = new Dictionary<Character, (double, Vitals, Observation)>();
            public readonly Dictionary<Character, Queue<(double At, float[] Values)>> signHistory = new Dictionary<Character, Queue<(double, float[])>>();
            public readonly Dictionary<Character, string> lastSaid = new Dictionary<Character, string>();
            public readonly Dictionary<Character, (double At, Gravity Level)> lastSaidAt = new Dictionary<Character, (double, Gravity)>();
            public readonly Dictionary<Character, double> offDutyAt = new Dictionary<Character, double>();
            public readonly Dictionary<Character, List<double>> faints = new Dictionary<Character, List<double>>();
            public readonly HashSet<Character> wasDown = new HashSet<Character>();
            public string[] sampled;
#if SERVER
            public float holdUsed;
            public Character holdFor;
            public double holdWorkerSeen = double.NaN;
            public double nextHold;
            public int holdDoomed;
            public readonly HashSet<Character> holdAnnounced = new HashSet<Character>();
            public readonly Dictionary<Character, (double At, string Why)> holdEnded = new Dictionary<Character, (double, string)>();
            public readonly Dictionary<Character, (double At, string End, double Quiet)> holdEndPending = new Dictionary<Character, (double, string, double)>();
            public readonly Dictionary<Character, double> holdUp = new Dictionary<Character, double>();
            public double clockStoppedSince = double.NaN;
            public bool stoppedClear;
#endif
            public readonly Dictionary<Character, Outlook> outlooks = new Dictionary<Character, Outlook>();
            public readonly Dictionary<Character, Track> tracks = new Dictionary<Character, Track>();
            public readonly Dictionary<Character, double> called = new Dictionary<Character, double>();
            public readonly List<Part> parts = new List<Part>();
            public double nextUpdate;
            public int urgentCalls;
        }
    }
}
