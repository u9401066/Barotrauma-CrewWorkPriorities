using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Readiness"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Readiness
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 149;
            public readonly List<string> buyLines = new List<string>();
            public IEnumerator<int> stepping;
            public List<string> stepProblems;
            public List<string> stepAll;
            public double lastStep = double.NaN;
            public double nextUpdate;
            public double nextCheck;
            public double lastReport = double.NegativeInfinity;
            public int reports;
            public string lastText;
            public List<string> cachedProblems;
            public double cachedAt = double.NegativeInfinity;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 150;
            public bool devicesSaid;
        }
    }
}
