using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="WorkBoard"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class WorkBoard
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 222;
            public readonly List<Pending> queue = new List<Pending>();
            public readonly List<Pending> running = new List<Pending>();
            public bool wideDue;
            public int Applied;
            public string saidCritical = "";
            public double saidAt = double.NegativeInfinity;
            public string notedSet = "";
            public readonly List<PlanGrant> budgetGrants = new List<PlanGrant>();
            public readonly List<GrantBudget> budgetCaps = new List<GrantBudget>();
            public readonly List<int> budgetDrop = new List<int>();
            public int[] budgetCuts = new int[4];
            public readonly List<int> droppedGroup = new List<int>();
            public readonly Dictionary<WorkKey, int> droppedKeys = new Dictionary<WorkKey, int>();
            public int BudgetCuts;
            public int BudgetOver;
            public string budgetOverWhy;
            public readonly Dictionary<(int, WorkKey), CellTerms> cells = new Dictionary<(int, WorkKey), CellTerms>();
            public readonly Dictionary<(int, WorkKey), Appraisal> appraisals = new Dictionary<(int, WorkKey), Appraisal>();
            public readonly Dictionary<WorkKey, Stake> stakes = new Dictionary<WorkKey, Stake>();
            public readonly Dictionary<WorkKey, Layer> layers = new Dictionary<WorkKey, Layer>();
            public readonly Dictionary<WorkKey, int> passed = new Dictionary<WorkKey, int>();
            public readonly List<BidderCell> pending = new List<BidderCell>();
            public int aboard;
            public double knee = double.PositiveInfinity;
            public readonly List<WorkOffer> boardOffers = new List<WorkOffer>();
            public readonly List<WorkOffer> allOffers = new List<WorkOffer>();
            public readonly List<BidRow> boardBids = new List<BidRow>();
            public readonly List<LeaseRow> leaseRows = new List<LeaseRow>();
            public readonly List<Character> candidates = new List<Character>();
            public readonly List<(Character Bot, float Neutral, float Personal)> rowsNow = new List<(Character, float, float)>();
            public readonly Dictionary<(int, WorkKey), MindVerdict> verdicts = new Dictionary<(int, WorkKey), MindVerdict>();
            public readonly Dictionary<(int, WorkKey), int> askedDry = new Dictionary<(int, WorkKey), int>();
            public readonly Dictionary<(int, WorkKey), float> secondsTo = new Dictionary<(int, WorkKey), float>();
            public readonly Dictionary<(int, WorkKey), double> declineSaid = new Dictionary<(int, WorkKey), double>();
            public readonly Dictionary<WorkKey, int> shadowSaid = new Dictionary<WorkKey, int>();
            public readonly Dictionary<WorkKey, double> declinedSince = new Dictionary<WorkKey, double>();
            public readonly Dictionary<WorkKey, Layer> grantLayers = new Dictionary<WorkKey, Layer>();
            public int DockScoped;
            public int scopedNow;
            public bool dockScopeSaid;
            public double nextTick;
            public bool computing;
            public bool liveChecked;
            public bool modeSaid;
            public int overBudget;
            public bool budgetSaid;
            public int Reentries;
            public int Mutations;
            public int Ticks;
            public int SlowTicks;
            public int quietTicks;
            public int solveTicks;
            public long quietTime;
            public long solveTime;
            public bool solved;
            public double LastTickMs;
            public bool solvePending;
            public double solveAt;
            public long tickTicks;
            public readonly List<BidRow> lastBids = new List<BidRow>();
            public readonly Dictionary<WorkKey, PlanGrant> LastGrants = new Dictionary<WorkKey, PlanGrant>();
            public readonly List<AgendaRow> LastAgenda = new List<AgendaRow>();
            public readonly List<BacklogRow> LastBacklog = new List<BacklogRow>();
            public readonly Dictionary<Character, int> objectiveCounts = new Dictionary<Character, int>();
            public int loudLetters;
            public readonly Dictionary<WorkKey, DeadLetter> deadLetters = new Dictionary<WorkKey, DeadLetter>();
            public readonly Dictionary<(WorkKey, string), double> deadSaid = new Dictionary<(WorkKey, string), double>();
            public readonly Dictionary<string, int> deadReasons = new Dictionary<string, int>();
            public readonly HashSet<WorkKey> deadSeen = new HashSet<WorkKey>();
            public int DeadCount;
            public int DeadLife;
            public int DeadShip;
            public int DeadWithoutReason;
            public readonly Dictionary<int, (byte Band, bool Fire)> hullStates = new Dictionary<int, (byte, bool)>();
            public readonly Dictionary<int, byte> gapStates = new Dictionary<int, byte>();
            public readonly Dictionary<WorkKey, int> feedVersions = new Dictionary<WorkKey, int>();
            public readonly HashSet<int> leaseIds = new HashSet<int>();
            public int rosterHash;
            public long solvedVersion = -1;
            public double nextSolve;
            public double timerDue = double.PositiveInfinity;
            public int Solves;
            public int SolvesSkipped;
            public int SolvesByEvent;
            public int SolvesByKnee;
            public int SolvesByTime;
            public readonly Dictionary<WorkKey, (int Bot, double Since)> holderBlockedSince = new Dictionary<WorkKey, (int, double)>();
            public readonly HashSet<WorkKey> graceKeys = new HashSet<WorkKey>();
            public int InvariantFailures;
            public readonly List<(WorkKind Kind, string Why, double At)> isolations = new List<(WorkKind, string, double)>();
            public int isolatedWhileOn;
            public readonly HashSet<(int, WorkKey)> orderAsked = new HashSet<(int, WorkKey)>();
            public readonly HashSet<(int, WorkKey)> orderTried = new HashSet<(int, WorkKey)>();
            public readonly Dictionary<WorkKey, double> orderAskedAt = new Dictionary<WorkKey, double>();
            public int OrderAsks;
            public string recordPath;
            public long recordBytes;
            public bool recordStopped;
            public int Recorded;
            public readonly Dictionary<WorkKey, double> declinedBefore = new Dictionary<WorkKey, double>();
            public readonly StringBuilder recordLine = new StringBuilder(4096);
            public readonly StringBuilder recordWaiting = new StringBuilder();
            public double recordDue;
            public readonly HashSet<(int, WorkKey)> restBest = new HashSet<(int, WorkKey)>();
            public readonly HashSet<WorkKey> saidKeys = new HashSet<WorkKey>();
            public double leftAt = double.NegativeInfinity;
            public string silentSet = "";
            public BoardMode? modeOverride;
            public readonly Dictionary<WorkKind, BoardMode> kindOverride = new Dictionary<WorkKind, BoardMode>();
            public readonly Dictionary<WorkKind, int> strikes = new Dictionary<WorkKind, int>();
            public readonly HashSet<WorkKind> struck = new HashSet<WorkKind>();
            public readonly HashSet<WorkKind> struckThisTick = new HashSet<WorkKind>();
            public int computeFailures;
            public bool boardStruck;
        }
    }
}
