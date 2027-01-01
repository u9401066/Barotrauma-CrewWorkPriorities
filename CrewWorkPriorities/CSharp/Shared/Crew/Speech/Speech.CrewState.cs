using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Speech"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Speech
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 180;
            public readonly Dictionary<string, (Character Bot, double Until, Line Pending)> events = new Dictionary<string, (Character, double, Line)>(StringComparer.Ordinal);
            public readonly Dictionary<Character, Queue<double>> botTimes = new Dictionary<Character, Queue<double>>();
            public readonly Queue<double> shipTimes = new Queue<double>();
            public int capSaid;
            public int exemptLife;
            public int exemptSink;
            public int exemptReply;
            public int droppedSame;
            public int droppedBot;
            public int droppedShip;
            public int droppedUntimely;
            public int droppedChatter;
            public readonly Dictionary<Character, double> toldAt = new Dictionary<Character, double>();
            public readonly int[] told = new int[3];
            public readonly Queue<double> toldTimes = new Queue<double>();
            public int toldMost;
            public readonly List<Line> queue = new List<Line>();
            public readonly List<Handoff> handoffs = new List<Handoff>();
            public double nextHandoff;
            public readonly Dictionary<(Character, Identifier), double> botUntil = new Dictionary<(Character, Identifier), double>();
            public readonly Dictionary<Identifier, double> crewUntil = new Dictionary<Identifier, double>();
            public readonly Dictionary<Character, double> botFree = new Dictionary<Character, double>();
            public double crewFree;
            public double chatterFree;
            public readonly int[] said = new int[4];
            public readonly int[] topicSaid = new int[Enum.GetValues(typeof(Topic)).Length];
            public int mutedRepeat;
            public int mutedBusy;
            public int mutedLevel;
            public int mutedTopic;
            public int mutedStale;
            public int mutedVanilla;
            public readonly Dictionary<Identifier, double> crewLineSaid = new Dictionary<Identifier, double>();
            public readonly Dictionary<Identifier, double> quietSaid = new Dictionary<Identifier, double>();
            public int mutedQuiet;
            public bool sending;
        }
    }
}
