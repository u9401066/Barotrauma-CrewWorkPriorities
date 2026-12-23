using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="WeldReach"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class WeldReach
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 219;
            public bool? boardSwitch;
            public readonly Dictionary<Gap, (Character Bot, AIObjectiveFoamGrenade Objective)> boardFoams = new Dictionary<Gap, (Character, AIObjectiveFoamGrenade)>();
            public AIObjectiveOutsideWeld outside;
            public Verdict outsideFor;
            public double outsideNext;
            public bool outsideLapsed;
            public int trips;
            public int sealedOutside;
            public readonly Dictionary<Character, Extension> extensions = new Dictionary<Character, Extension>();
            public readonly Dictionary<Character, Watch> watches = new Dictionary<Character, Watch>();
            public readonly Dictionary<Gap, Verdict> verdicts = new Dictionary<Gap, Verdict>();
            public readonly HashSet<Gap> distrusted = new HashSet<Gap>();
            public readonly Dictionary<Gap, double> hazardNoted = new Dictionary<Gap, double>();
            public readonly HashSet<Gap> foamed = new HashSet<Gap>();
            public readonly HashSet<Gap> told = new HashSet<Gap>();
            public double nextReview;
            public int Extended;
            public int Judged;
            public readonly int[] ByMethod = new int[Enum.GetValues(typeof(Method)).Length];
            public float TestBeamCap;
            public readonly Dictionary<Gap, Trial> trials = new Dictionary<Gap, Trial>();
        }
    }
}
