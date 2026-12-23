using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Investigation"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Investigation
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 97;
            public int ClueCount;
            public int Looked;
            public int Expired;
            public readonly List<int> runKeys = new List<int>();
            public readonly Dictionary<int, Awareness.Clue> runClues = new Dictionary<int, Awareness.Clue>();
            public readonly Dictionary<int, string> lastBlock = new Dictionary<int, string>();
            public readonly Dictionary<int, double> lastFeasible = new Dictionary<int, double>();
            public readonly Dictionary<Hull, double> seenAt = new Dictionary<Hull, double>();
            public readonly Dictionary<BoardLease, Survey> surveys = new Dictionary<BoardLease, Survey>();
            public readonly Dictionary<int, SurveyJob> surveyJobs = new Dictionary<int, SurveyJob>();
            public readonly Dictionary<Awareness.Clue, HashSet<Character>> tried = new Dictionary<Awareness.Clue, HashSet<Character>>();
            public double nextUpdate;
            public int sent;
            public int found;
            public int nothing;
            public int failed;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 98;
            public Tracked<ClueState, ClueEvent> clueRuns;
            public float clueHorizon = float.NaN;
        }
    }
}
