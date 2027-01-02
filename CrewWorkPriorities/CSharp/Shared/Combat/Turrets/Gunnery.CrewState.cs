using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Gunnery"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Gunnery
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 75;
            public double nextDefence;
            public readonly Dictionary<Character, PostDefence> postDefences = new Dictionary<Character, PostDefence>();
            public readonly Dictionary<Hull, double> blockedPosts = new Dictionary<Hull, double>();
            public double lastIncoming = double.NegativeInfinity;
            public double monsterAt = double.NegativeInfinity;
            public readonly Dictionary<Item, double> reachedAt = new Dictionary<Item, double>();
            public readonly Dictionary<int, (int Now, int Most, double At)> enemyTurrets = new Dictionary<int, (int, int, double)>();
            public readonly Dictionary<Character, float> monsterLeft = new Dictionary<Character, float>();
            public float monsterWork;
            public float monsterDone;
            public float gunSpent;
            public FightRepairFacts facts;
            public FightForecast forecast;
            public double fireSince = double.NaN;
            public double balanceAt = double.NaN;
            public bool underFire;
            public bool callOff;
            public FightSeats seats;
            public int seatsWanted;
            public readonly Dictionary<Character, (double At, float Dist, bool Shrank)> approach = new Dictionary<Character, (double, float, bool)>();
            public readonly Dictionary<BoardLease, double> awayFrom = new Dictionary<BoardLease, double>();
            public readonly Dictionary<Item, double> playerSince = new Dictionary<Item, double>();
            public readonly Dictionary<Item, WorkOffer> gunOffers = new Dictionary<Item, WorkOffer>();
            public readonly HashSet<WorkKey> published = new HashSet<WorkKey>();
            public readonly Dictionary<(Character Bot, Item Gun), double> refused = new Dictionary<(Character, Item), double>();
            public double fightFrom = double.NaN;
            public double fightReady = double.NaN;
            public double fightCalm = double.NaN;
            public string fightHow;
            public int fightMoves;
            public int fightSeated;
            public readonly Dictionary<Character, int> fightMovesBy = new Dictionary<Character, int>();
            public int roundsOut;
            public int roundsIn;
            public int mendedUnderFire;
            public int calledOff;
            public double secondsFire;
            public double secondsManned;
            public double secondsEmpty;
            public double stateAt = double.NegativeInfinity;
            public double losingSince = double.NaN;
            public double stuckSince = double.NaN;
            public double wayOutAt = double.NegativeInfinity;
            public int mendedFrom;
            public bool wayOutNamed;
            public string stateKey = "";
            public Character lead;
            public Vector2 leadVelocity;
            public float leadArrival;
            public Vector2 leadPos;
            public bool leadBig;
            public double lastLead = double.NegativeInfinity;
            public bool leadFresh;
            public BoardLease mateLease;
            public double mateLostAt = double.NaN;
            public readonly Dictionary<BoardLease, AIObjective> bound = new Dictionary<BoardLease, AIObjective>();
            public List<Gun> planGuns = new List<Gun>();
            public List<Character> planBots = new List<Character>();
            public List<PlanGun> planGunViews = new List<PlanGun>();
            public List<PlanHand> planHands = new List<PlanHand>();
            public int planSeats;
            public int? stationGoal;
            public int[] planResult = Array.Empty<int>();
            public double lastAlarm = double.NegativeInfinity;
            public double sectorMoveAt = double.NegativeInfinity;
            public int sectorOut;
            public double headingMoveAt = double.NegativeInfinity;
            public Character mate;
            public AIObjectiveOperateItem mateWatch;
            public double mateMoveAt = double.NegativeInfinity;
            public int mateOut;
            public double mateAway = double.NaN;
            public double mateEndAt = double.NegativeInfinity;
            public bool mateEndFree;
            public int MatePicks;
            public int MateHeld;
            public double mateHeldFor = double.NaN;
            public double lastMatePick = double.NegativeInfinity;
            public readonly Dictionary<(Character Bot, Item Gun), double> mateRefused = new Dictionary<(Character, Item), double>();
            public int MateTooSoon;
            public double MateShortest = double.PositiveInfinity;
            public bool atStations;
            public double musterUntil = double.NegativeInfinity;
            public double unreachedSince = double.NaN;
            public Character unreached;
            public bool postStakesWere;
            public double PostStakesSince = double.NaN;
            public readonly HashSet<Character> careKeys = new HashSet<Character>();
            public int reserveKeys;
            public string reserveNote;
            public readonly HashSet<Character> staleNoted = new HashSet<Character>();
            public readonly HashSet<Character> hiddenNoted = new HashSet<Character>();
            public readonly Dictionary<Character, Post> posts = new Dictionary<Character, Post>();
            public readonly HashSet<AIObjective> postObjectives = new HashSet<AIObjective>();
            public int Reserve;
            public readonly Dictionary<Character, Contact> contacts = new Dictionary<Character, Contact>();
            public readonly Dictionary<Character, double> callouts = new Dictionary<Character, double>();
            public readonly List<Gun> guns = new List<Gun>();
            public readonly Dictionary<Item, double> failed = new Dictionary<Item, double>();
            public readonly Dictionary<Character, double> lastMove = new Dictionary<Character, double>();
            public double nextUpdate;
            public double nextScan;
            public Character watcher;
            public AIObjectiveOperateItem watch;
            public bool seatedDocked;
            public Character relieved;
            public AIObjectiveOperateItem relievedWatch;
            public double relievedSince;
            public string lastNote;
            public double alertUntil = double.NegativeInfinity;
            public bool alerted;
            public readonly HashSet<Character> reported = new HashSet<Character>();
            public readonly double[] sideSaid = Enumerable.Repeat(double.NegativeInfinity, 8).ToArray();
            public bool stationsCalled;
            public double nextBattleCall;
            public double calmSince = double.NaN;
            public double bossUntil = double.NegativeInfinity;
            public Character boss;
            public readonly HashSet<Character> bossesCalled = new HashSet<Character>();
            public double excessSince = double.NaN;
        }
    }
}
