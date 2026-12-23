using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Surgery"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Surgery
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 200;
            public readonly Dictionary<Op, (Station Bed, Character Holder)> bedPulls = new Dictionary<Op, (Station, Character)>();
            public readonly Dictionary<Character, OpWant> wants = new Dictionary<Character, OpWant>();
            public readonly Dictionary<Character, double> carryDue = new Dictionary<Character, double>();
            public readonly Dictionary<Character, (double At, int Times)> carryAsked = new Dictionary<Character, (double, int)>();
            public readonly Dictionary<Character, PlayerQuestion> consents = new Dictionary<Character, PlayerQuestion>();
            public readonly Dictionary<Op, HashSet<Identifier>> fetchSaid = new Dictionary<Op, HashSet<Identifier>>();
            public readonly List<(Identifier Id, bool More)> fetchList = new List<(Identifier, bool)>();
            public readonly Dictionary<Character, double> treatingFirst = new Dictionary<Character, double>();
            public readonly Dictionary<Character, double> airwayFirst = new Dictionary<Character, double>();
            public int WorstEvictions;
            public readonly Dictionary<Character, LeftCut> leftCuts = new Dictionary<Character, LeftCut>();
            public readonly Dictionary<Character, double> examined = new Dictionary<Character, double>();
            public readonly Dictionary<(Character, Character), (double At, Decision D, Plan P)> decisions = new Dictionary<(Character, Character), (double, Decision, Plan)>();
            public readonly Dictionary<(Character, bool, bool), (double At, Need N)> needs = new Dictionary<(Character, bool, bool), (double, Need)>();
            public readonly Dictionary<(Character, ISpatialEntity), (double At, bool Safe, string Why)> routes = new Dictionary<(Character, ISpatialEntity), (double, bool, string)>();
            public readonly HashSet<Character> heldSaid = new HashSet<Character>();
            public readonly Dictionary<Character, Op> ops = new Dictionary<Character, Op>();
            public readonly Dictionary<Character, double> opCooldowns = new Dictionary<Character, double>();
            public readonly Dictionary<Character, string> opNotes = new Dictionary<Character, string>();
            public int opStarted;
            public int opDone;
            public int opAborted;
            public int opClosedUp;
            public double nextOperate;
            public bool offBoardSaid;
            public readonly HashSet<Character> toldNoOp = new HashSet<Character>();
            public readonly HashSet<Character> knownCuts = new HashSet<Character>();
            public readonly Dictionary<Character, PlayerNote> playerNotes = new Dictionary<Character, PlayerNote>();
            public readonly Dictionary<Character, Promise> promises = new Dictionary<Character, Promise>();
            public readonly List<(int Slot, Worth Worth)> clearable = new List<(int, Worth)>();
            public readonly Dictionary<Character, (WorkKey Key, string Label, double At)> handoffs = new Dictionary<Character, (WorkKey, string, double)>();
            public readonly Dictionary<Character, StationWait> stationWaits = new Dictionary<Character, StationWait>();
            public int StationReasons;
            public readonly Dictionary<ItemPrefab, Kind> kinds = new Dictionary<ItemPrefab, Kind>();
            public readonly List<Station> stations = new List<Station>();
            public readonly HashSet<Item> suspectSaid = new HashSet<Item>();
            public readonly Dictionary<Character, (double At, List<Identifier> Ids, int CloseNeed, Character Surgeon)> missing = new Dictionary<Character, (double, List<Identifier>, int, Character)>();
            public int gateNeed = 1;
            public Character gateSurgeon;
            public readonly Dictionary<Character, double> gatePassed = new Dictionary<Character, double>();
            public readonly HashSet<Identifier> surgeryTools = new HashSet<Identifier>();
            public readonly List<Identifier> gateMissing = new List<Identifier>();
            public readonly List<(Item Item, SupplyMiss Why)> explained = new List<(Item, SupplyMiss)>();
            public readonly Dictionary<Character, (double At, Knife Where)> knives = new Dictionary<Character, (double, Knife)>();
            public readonly System.Collections.Generic.Dictionary<Character, double> fetchNoted = new System.Collections.Generic.Dictionary<Character, double>();
            public readonly System.Collections.Generic.Dictionary<Character, string> failures = new System.Collections.Generic.Dictionary<Character, string>();
            public readonly Dictionary<Character, string> urgentSaid = new Dictionary<Character, string>();
            public readonly Dictionary<Character, Job> jobs = new Dictionary<Character, Job>();
            public readonly Dictionary<Character, double> cooldowns = new Dictionary<Character, double>();
            public readonly Dictionary<(Character, Identifier), double> recalls = new Dictionary<(Character, Identifier), double>();
            public readonly Dictionary<Character, string> notes = new Dictionary<Character, string>();
            public readonly Dictionary<(Character, string), double> printed = new Dictionary<(Character, string), double>();
            public int dragged;
            public int stretchered;
            public int walked;
            public int stopped;
            public int failed;
            public int dropped;
            public int released;
            public double nextTick;
            public double nextGuard;
            public double nextStations;
            public Call call;
            public double nextCall = GameClock.Now + CallGap;
            public readonly Dictionary<Character, double> callRest = new Dictionary<Character, double>();
            public string callWait;
            public int called;
            public int calledOff;
            public readonly Dictionary<(Character, Identifier), bool> toldWaits = new Dictionary<(Character, Identifier), bool>();
            public bool? stayDocked;
            public double nextTell;
            public double calmAt = double.NaN;
        }
    }
}
