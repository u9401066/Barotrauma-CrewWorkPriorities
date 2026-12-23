using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="ReactorFuel"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class ReactorFuel
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 147;
            public readonly Dictionary<Item, double> burnTried = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> relievedAt = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> nextBurnUp = new Dictionary<Item, double>();
            public bool? ownerSwitch;
            public readonly System.Collections.Generic.Dictionary<Item, (double At, bool Any)> regularHands = new System.Collections.Generic.Dictionary<Item, (double, bool)>();
            public int ownerGrants;
            public readonly int[] modeStarts = new int[6];
            public int autoDone;
            public int yields;
            public int playerKept;
            public int unheldSeconds;
            public int nonOwnerZero;
            public readonly Dictionary<Character, double> nonOwnerAt = new Dictionary<Character, double>();
            public readonly Dictionary<Item, double> idleSince = new Dictionary<Item, double>();
            public readonly Dictionary<ItemPrefab, float> recycleMax = new Dictionary<ItemPrefab, float>();
            public double nextWarnCheck;
            public double warnedAt = double.NegativeInfinity;
            public float warnedLeft = float.PositiveInfinity;
            public readonly List<Stowing> stowing = new List<Stowing>();
            public int stowedHome;
            public int stowedEmpty;
            public int stowedLeft;
            public readonly Dictionary<Item, Warden> wardens = new Dictionary<Item, Warden>();
            public readonly List<WardenRecord> records = new List<WardenRecord>();
            public int stretches;
            public int recalls;
            public int swapCount;
            public int lateSwaps;
            public int earlySwaps;
            public int dangerFallbacks;
            public int fallbacks;
            public int reliefs;
            public float pulledSum;
            public float holdSeconds;
            public readonly List<string> clockMisses = new List<string>();
            public int clockDeaths;
            public readonly HashSet<Item> shadowYielding = new HashSet<Item>();
            public double shadowNext = double.NegativeInfinity;
            public readonly Dictionary<Character, double> stuck = new Dictionary<Character, double>();
            public readonly Dictionary<Item, Watch> watches = new Dictionary<Item, Watch>();
            public readonly Dictionary<Item, Job> jobs = new Dictionary<Item, Job>();
            public readonly Dictionary<Item, double> badSpares = new Dictionary<Item, double>();
            public readonly Dictionary<(ItemPrefab, ItemPrefab), float> heats = new Dictionary<(ItemPrefab, ItemPrefab), float>();
            public readonly List<Item> stationReactors = new List<Item>();
            public double nextUpdate;
            public double nextScan;
            public int swapped;
            public int relieved;
            public int failedSwaps;
            public int balanced;
            public int burnedUp;
            public int besides;
            public int cleared;
            public double balanceNote;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 148;
            public float voyageRate;
        }
    }
}
