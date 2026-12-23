using Barotrauma;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SurgicalStock"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SurgicalStock
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 202;
            public readonly List<StockTarget> fresh = new List<StockTarget>();
            public readonly List<(string Item, string Label, int Want)> freshReports = new List<(string, string, int)>();
            public readonly List<Identifier[]> slots = new List<Identifier[]>();
            public readonly List<(Identifier[] Fits, int Tables)> slotRows = new List<(Identifier[], int)>();
            public readonly List<(Identifier Item, bool Urgent)> opItems = new List<(Identifier, bool)>();
            public double next;
            public bool countedOn = true;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 203;
            public readonly List<StockTarget> rows = new List<StockTarget>();
            public readonly List<(string Item, string Label, int Want)> reports = new List<(string, string, int)>();
            public List<StockTarget> appliedTo;
            public List<StockTarget> applied;
        }
    }
}
