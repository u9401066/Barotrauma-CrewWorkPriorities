using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="SurgeryJobs"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class SurgeryJobs
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 201;
            public readonly Dictionary<string, int> noneWhy = new Dictionary<string, int>();
            public readonly Dictionary<Surgery.Op, double> bareSince = new Dictionary<Surgery.Op, double>();
            public int RoundLeases;
            public int RoundCloses;
            public int RoundNone;
            public int RoundHandoffs;
            public int RoundOffBoard;
            public readonly HashSet<Surgery.Op> offNoted = new HashSet<Surgery.Op>();
            public readonly Dictionary<int, Record> records = new Dictionary<int, Record>();
            public readonly Dictionary<Character, (WorkKey Key, string Label)> tethers = new Dictionary<Character, (WorkKey, string)>();
            public double offeredAt = double.NaN;
        }
    }
}
