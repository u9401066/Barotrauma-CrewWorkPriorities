using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Awareness"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Awareness
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 6;
            public readonly Dictionary<Hull, (int Crew, int Dwellers)> airPeople = new Dictionary<Hull, (int, int)>();
            public readonly List<Hull> airRooms = new List<Hull>();
            public readonly Dictionary<Character, double> slept = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> caughtNoted = new Dictionary<Character, double>();
            public readonly List<Clue> clues = new List<Clue>();
            public double fireKnownAt = double.NegativeInfinity;
            public readonly List<Character> dwellers = new List<Character>();
            public int dwellerReports;
            public readonly Dictionary<Hull, double> heldNoted = new Dictionary<Hull, double>();
            public readonly Dictionary<Hull, double> unknownNoted = new Dictionary<Hull, double>();
            public readonly Dictionary<Character, double> asked = new Dictionary<Character, double>();
            public readonly Dictionary<(Kind, Entity), Event> events = new Dictionary<(Kind, Entity), Event>();
            public readonly HashSet<Character> upright = new HashSet<Character>();
            public readonly Dictionary<Hull, RoomReading> observed = new Dictionary<Hull, RoomReading>();
            public readonly List<Character> crew = new List<Character>();
            public readonly Dictionary<Character, WifiComponent> radioOut = new Dictionary<Character, WifiComponent>();
            public readonly List<ItemComponent> detectors = new List<ItemComponent>();
            public readonly List<(Character Who, Event Event, string How)> finders = new List<(Character, Event, string)>();
            public readonly HashSet<Hull> seen = new HashSet<Hull>();
            public readonly List<(string Source, string What)> alarms = new List<(string, string)>();
            public double nextDetectorScan;
            public bool speaking;
            public bool saying;
            public readonly Dictionary<Character, double> nextLineBy = new Dictionary<Character, double>();
            public readonly Dictionary<string, double> recentLines = new Dictionary<string, double>();
            public readonly List<string> oldLines = new List<string>();
            public double nextLine;
            public (Character Giver, Identifier Order, double Time) lastOrder;
            public int mutedLines;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 7;
            public double smokeQuietUntil;
            public int lastClueId;
        }
    }
}
