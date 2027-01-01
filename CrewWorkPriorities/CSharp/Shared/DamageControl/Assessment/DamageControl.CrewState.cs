using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DamageControl"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DamageControl
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 36;
            public readonly Dictionary<Gap, float> holeFlow = new Dictionary<Gap, float>();
            public readonly Dictionary<Gap, (float Open, double At)> wallOpen = new Dictionary<Gap, (float, double)>();
            public readonly List<Gap> tankGaps = new List<Gap>();
            public readonly Dictionary<Hull, double> openedIn = new Dictionary<Hull, double>();
            public readonly Dictionary<Hull, float> hitIn = new Dictionary<Hull, float>();
            public float openedSum;
            public float mendedSum;
            public double attackAt = double.NaN;
            public float heavyBudget = float.PositiveInfinity;
            public FightRoom fightTanks;
            public double LastBroken = double.NegativeInfinity;
            public int HolesMended;
            public bool innerHolesSaid;
            public readonly List<Pool> pools = new List<Pool>();
            public readonly Dictionary<Hull, Pool> poolOf = new Dictionary<Hull, Pool>();
            public readonly HashSet<Hull> ballast = new HashSet<Hull>();
            public readonly Dictionary<Hull, string> ballastWhy = new Dictionary<Hull, string>();
            public readonly Dictionary<Hull, int> signalSeen = new Dictionary<Hull, int>();
            public readonly Dictionary<Hull, (float Oxygen, double At, float Rate)> air = new Dictionary<Hull, (float, double, float)>();
            public readonly List<Threat> Threats = new List<Threat>();
            public float batteryCharge;
            public float chargeRate;
            public float lastCharge = float.NaN;
            public double lastChargeAt;
            public float FloodClock = float.PositiveInfinity;
            public float BuoyancyClock = float.PositiveInfinity;
            public float CrushClock = float.PositiveInfinity;
            public float PowerClock = float.PositiveInfinity;
            public float GuardedClock = float.PositiveInfinity;
            public float AirClock = float.PositiveInfinity;
            public string Guarded = "";
            public int DryBreaches;
            public int WetBreaches;
            public double TestCrisisUntil;
            public readonly List<(Hull Hull, float Seconds)> airSeconds = new List<(Hull, float)>();
            public float floodSpace;
            public float floodRate;
            public readonly double[] ledgerRan = { double.NaN, double.NaN, double.NaN, double.NaN };
            public double ClocksAt = double.NaN;
            public (double At, float Seconds) LedgerAirSample = (double.NaN, float.PositiveInfinity);
            public readonly Dictionary<Hull, (string Why, double At)> pumpSaid = new Dictionary<Hull, (string, double)>();
            public readonly Dictionary<Item, double> handSince = new Dictionary<Item, double>();
            public readonly Dictionary<Item, StarvedLoad> starvedLoads = new Dictionary<Item, StarvedLoad>();
            public readonly Dictionary<Item, bool> starvedSeen = new Dictionary<Item, bool>();
            public readonly Dictionary<Item, StarvedCause> starvedRound = new Dictionary<Item, StarvedCause>();
            public double starvedTickAt = double.NaN;
            public readonly Dictionary<Item, PowerWalk> starvedWalks = new Dictionary<Item, PowerWalk>();
            public readonly Dictionary<Connection, Connection> walkFrom = new Dictionary<Connection, Connection>();
            public readonly Queue<Connection> walkQueue = new Queue<Connection>();
            public readonly List<Gap> stationBreaches = new List<Gap>();
            public readonly Dictionary<Hull, bool> stationTrouble = new Dictionary<Hull, bool>();
            public int stationWasLevel;
            public double stationLevelAt;
            public int StationFlooded;
            public int StationLevelNow;
            public bool StationSuitUp;
            public readonly Dictionary<Gap, float> breachClocks = new Dictionary<Gap, float>();
            public double lastTrigger = double.NegativeInfinity;
            public double lastFlood = double.NegativeInfinity;
            public readonly Dictionary<Hull, int> rings = new Dictionary<Hull, int>();
            public readonly HashSet<Item> emergency = new HashSet<Item>();
            public readonly Dictionary<Item, ReactorNeed> reactorNeeds = new Dictionary<Item, ReactorNeed>();
            public readonly Dictionary<Item, Character> reactorHands = new Dictionary<Item, Character>();
            public bool fuelAboard;
            public readonly Dictionary<ItemPrefab, DeviceInfo> devices = new Dictionary<ItemPrefab, DeviceInfo>();
            public readonly List<Item> batteries = new List<Item>();
            public readonly List<Item> loads = new List<Item>();
            public readonly List<Item> bridges = new List<Item>();
            public readonly List<Item> brokenLinks = new List<Item>();
            public readonly HashSet<Item> supplyPath = new HashSet<Item>();
            public readonly Dictionary<object, object> gridParent = new Dictionary<object, object>();
            public int pathSignature;
            public double nextPathScan;
            public readonly List<Item> outages = new List<Item>();
            public readonly Dictionary<Item, (Character Bot, double Time)> claims = new Dictionary<Item, (Character, double)>();
            public readonly Dictionary<(Character Bot, Item Item), double> deferred = new Dictionary<(Character, Item), double>();
            public bool Active;
            public bool SealTail;
            public double tailSince = double.NaN;
            public IReadOnlyList<Gap> KnownBreaches = new List<Gap>();
            public bool ReactorBroken;
            public int Breaches;
            public int FloodedRooms;
            public int StaleRooms;
            public bool ReactorOnline;
            public bool hasReactor;
            public float Battery = -1f;
            public bool BaseSealed = true;
            public bool Flooding;
            public int Level;
            public string CrisisReason = "";
            public double CrisisEnded = double.NegativeInfinity;
            public double lastCrisis = double.NegativeInfinity;
            public readonly Dictionary<Hull, (float Water, double Time, float Rate)> inflow = new Dictionary<Hull, (float, double, float)>();
        }
    }
}
