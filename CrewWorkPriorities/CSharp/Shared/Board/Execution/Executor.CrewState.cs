using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Executor"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Executor
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 56;
            public readonly Dictionary<AIObjective, List<BoardLease>> bound = new Dictionary<AIObjective, List<BoardLease>>();
            public readonly Dictionary<AIObjective, (float Ruled, float Result, bool Changed, double At)> last = new Dictionary<AIObjective, (float, float, bool, double)>();
            public readonly Dictionary<AIObjective, BoardLease> history = new Dictionary<AIObjective, BoardLease>();
        }

        internal static partial class Trips
        {
            /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
            private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

            /// <summary>One crew's, for a round.</summary>
            private sealed class CrewState : ModuleState
            {
                public const int Slot = 57;
                public readonly Dictionary<AIObjectiveManager, List<Live>> live = new Dictionary<AIObjectiveManager, List<Live>>();
                public readonly List<(Character Bot, TripEnding Ending)> unseen = new List<(Character, TripEnding)>();
                public readonly Dictionary<ushort, double> refuseSaid = new Dictionary<ushort, double>();
                public int Added;
                public int Refused;
                public int SilentReplaced;
                public int PlaceFailures;
                public readonly List<(Item Thing, Character Bot, GearKind Kind)> PendingPlaces = new List<(Item, Character, GearKind)>();
                public readonly List<AIObjective> atRisk = new List<AIObjective>();
                public double roundEndedAt = double.NaN;
                public double roundStartedAt = GameClock.Now;
            }

            /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
            private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

            /// <summary>One crew's, from load to unload.</summary>
            private sealed class SessionState : ModuleState
            {
                public const int Slot = 58;
                public readonly ConditionalWeakTable<AIObjective, TripEnding> endings = new ConditionalWeakTable<AIObjective, TripEnding>();
                public int PlaceFailuresLast = -1;
                public bool roundSeen;
                public readonly ConditionalWeakTable<AIObjective, object> refusedAdds = new ConditionalWeakTable<AIObjective, object>();
                public double lastRoundHours;
                public readonly ConditionalWeakTable<AIObjective, TripInfo> table = new ConditionalWeakTable<AIObjective, TripInfo>();
            }
        }
    }
}
