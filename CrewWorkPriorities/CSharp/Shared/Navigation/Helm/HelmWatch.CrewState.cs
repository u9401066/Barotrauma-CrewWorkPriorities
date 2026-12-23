using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="HelmWatch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class HelmWatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 82;
            public bool ascending;
            public double ascendSince = double.NaN;
            public double notSinkingSince = double.NaN;
            public double ascendStageAt = double.NegativeInfinity;
            public double episodeQuietSince = double.NaN;
            public Steering ascendHelm;
            public Vector2 ascendTarget;
            public bool startSaid;
            public bool handBackSaid;
            public bool cannotSaid;
            public string cannotJournaled;
            public double playerLastAt = double.NegativeInfinity;
            public string ascendBlock = "";
            public double settledAt = double.NegativeInfinity;
            public (double At, bool May) lastAscendWrite = (double.NegativeInfinity, true);
            public readonly Dictionary<int, bool> wiredHelms = new Dictionary<int, bool>();
            public BoardLease helmLease;
            public WorkOffer offer;
            public bool offered;
            public bool partyOffer;
            public double offeredSince = double.NaN;
            public double leaseLostAt = double.NaN;
            public string offerWhy = "";
            public (double At, float Dist, bool Shrank) approach = (double.NegativeInfinity, 0f, false);
            public double awaySince = double.NaN;
            public double playerSince = double.NaN;
            public bool PlayerOutside;
            public int lastHelmsman;
            public double lastChange = double.NegativeInfinity;
            public HandOver lastCause;
            public int changes;
            public int byDown;
            public int byOrder;
            public int byUnfit;
            public int byOther;
            public int QuickChanges;
            public bool noneSaid;
            public WhyId noGrantWhy;
            public int NoGrants;
            public readonly List<Character> playersOut = new List<Character>();
            public readonly Dictionary<Character, double> pilotTold = new Dictionary<Character, double>();
            public Character helmsman;
            public AIObjectiveOperateItem watch;
            public Steering helm;
            public double lastPlayerAt = double.NegativeInfinity;
            public double nextUpdate;
            public double failedUntil;
            public bool holdSet;
            public Vector2 holdPos;
            public string lastNote;
        }
    }
}
