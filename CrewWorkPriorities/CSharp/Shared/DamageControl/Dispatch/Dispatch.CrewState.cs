using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using static CrewWorkPriorities.Risk;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Dispatch"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Dispatch
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 43;
            public int sealSwitches;
            public int repairBeforeBreaches;
            public int secondPumpWaits;
            public readonly Dictionary<Character, (Gap Gap, double At)> lastSeal = new Dictionary<Character, (Gap, double)>();
            public bool regressionByIncidents;
            public double airStartAt = double.NegativeInfinity;
            public readonly HashSet<string> airCannotSaid = new HashSet<string>();
            public (Item Generator, RemedyKind Kind, double At) AirNeedLast = (null, RemedyKind.None, double.NegativeInfinity);
            public readonly Dictionary<WorkKey, BoardDuty> offered = new Dictionary<WorkKey, BoardDuty>();
            public readonly HashSet<WorkKey> offeredNow = new HashSet<WorkKey>();
            public readonly Dictionary<Character, Hand> handOf = new Dictionary<Character, Hand>();
            public readonly List<Pump> idlePumps = new List<Pump>();
            public bool boardUrgent;
            public readonly Dictionary<string, (int Players, double At)> welders = new Dictionary<string, (int, double)>();
            public readonly HashSet<WorkKey> openKeys = new HashSet<WorkKey>();
            public readonly Dictionary<WorkKey, WorkOffer> openBuilt = new Dictionary<WorkKey, WorkOffer>();
            public List<Job> openJobs = new List<Job>();
            public int openOccupied;
            public readonly List<StarvedFact> feedFacts = new List<StarvedFact>();
            public readonly Dictionary<Item, (StarvedCause Cause, double Since)> feedSaid = new Dictionary<Item, (StarvedCause, double)>();
            public readonly Dictionary<Item, double> relayAsked = new Dictionary<Item, double>();
            public bool feedBlindSaid;
            public readonly Dictionary<BoardLease, double> actingAt = new Dictionary<BoardLease, double>();
            public readonly Dictionary<BoardLease, SealRun> sealRuns = new Dictionary<BoardLease, SealRun>();
            public readonly HashSet<Gap> sealOffered = new HashSet<Gap>();
            public readonly List<Gap> heldGaps = new List<Gap>();
            public int weldersZeroed;
            public int sealOutside;
            public int sealFoam;
            public int sealUnoffered;
            public int sealStallMissed;
            public string sealUnofferedLast = "";
            public string sealStallLast = "";
            public int SharedSeconds;
            public int SealSafetySeconds;
            public long sharedAt = -1;
            public long sealSafetyAt = -1;
            public readonly List<Gap> whyGaps = new List<Gap>();
            public Hull whyHull;
            public long weldToolsAt = -1;
            public bool weldTools;
            public readonly Dictionary<Character, Assignment> duties = new Dictionary<Character, Assignment>();
            public string lastTop = "";
            public string lastPlan = "";
            public double lastThreatLog = double.NegativeInfinity;
            public int plans;
            public int changes;
            public string Stage = "";
            public bool HullFirst;
            public bool urgentNow;
            public double urgentAt = double.NegativeInfinity;
        }
    }
}
