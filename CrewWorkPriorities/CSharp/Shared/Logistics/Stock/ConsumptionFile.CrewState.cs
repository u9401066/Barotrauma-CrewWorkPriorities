using Barotrauma;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ConsumptionFile"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class ConsumptionFile
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 34;
            public bool loaded;
            public readonly Dictionary<StockId, Entry> entries = new Dictionary<StockId, Entry>();
            public readonly List<double> trips = new List<double>();
            public bool Ok = true;
            public bool loadFailed;
        }
    }
}
