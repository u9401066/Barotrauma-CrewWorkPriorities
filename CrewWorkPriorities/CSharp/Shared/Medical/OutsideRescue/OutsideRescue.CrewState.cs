using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="OutsideRescue"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class OutsideRescue
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 128;
            public int Retries;
            public int GaveUp;
            public int Silent;
            public readonly List<Hull> exits = new List<Hull>();
            public readonly Dictionary<Character, string> nobodySaid = new Dictionary<Character, string>();
            public readonly Dictionary<BoardLease, AIObjectiveOutsideRescue> granted = new Dictionary<BoardLease, AIObjectiveOutsideRescue>();
            public readonly Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub, bool CoverBeaten, float Band)> quiet = new Dictionary<Character, (string Cause, Character Enemy, Vector2? Spot, Submarine SpotSub, bool CoverBeaten, float Band)>();
            public readonly List<Character> quietGone = new List<Character>();
            public readonly HashSet<Character> outUnderCover = new HashSet<Character>();
            public readonly List<Character> beatenCover = new List<Character>();
            public readonly Dictionary<Character, Run> runs = new Dictionary<Character, Run>();
            public readonly List<Run> runList = new List<Run>();
            public readonly Dictionary<string, int> giveUpWhy = new Dictionary<string, int>(StringComparer.Ordinal);
            public int RunCount;
            public int Brought;
            public int Waited;
            public int ExitReused;
            public readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
            public readonly Dictionary<Character, Job> rescuers = new Dictionary<Character, Job>();
            public readonly Dictionary<Character, (string Reason, double Until)> cooldowns = new Dictionary<Character, (string, double)>();
            public readonly Dictionary<Character, (string Reason, double Next)> waits = new Dictionary<Character, (string, double)>();
            public readonly Dictionary<Character, double> waitNoted = new Dictionary<Character, double>();
            public double nextUpdate;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 129;
            public Tracked<RescueRunState, RescueRunEvent> runMachine;
            public float runWait = float.NaN;
        }
    }
}
