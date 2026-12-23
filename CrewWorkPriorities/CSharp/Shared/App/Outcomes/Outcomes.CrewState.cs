using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Outcomes"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Outcomes
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 122;
            public readonly HashSet<Hull> missWatched = new HashSet<Hull>();
            public bool missLooked;
            public int floodMisses;
            public int unsent;
            public readonly Dictionary<string, double> unheldSince = new Dictionary<string, double>();
            public readonly HashSet<string> seenClocks = new HashSet<string>();
            public readonly HashSet<int> threatRooms = new HashSet<int>();
            public double coordLast = double.NegativeInfinity;
            public Level coordLevel;
            public readonly List<(Character Shooter, Character Victim, Character Enemy, float ToEnemy)> friendlyHits = new List<(Character, Character, Character, float)>();
            public readonly Dictionary<(Character, Character), double> unretreated = new Dictionary<(Character, Character), double>();
            public readonly Dictionary<(Character, Character), double> unanswered = new Dictionary<(Character, Character), double>();
            public readonly HashSet<Character> reportedLast = new HashSet<Character>();
            public readonly List<Character> crew = new List<Character>();
            public readonly List<Character> bots = new List<Character>();
            public readonly List<Character> idle = new List<Character>();
            public readonly List<Character> idleOrdered = new List<Character>();
            public readonly List<Character> players = new List<Character>();
            public readonly Dictionary<Entity, Character> aims = new Dictionary<Entity, Character>();
            public readonly Dictionary<Character, Snapshot> snapshots = new Dictionary<Character, Snapshot>();
            public int rawBots;
            public int rawPlayers;
            public int rawHumans;
            public readonly Dictionary<Item, (Character Bot, double At)> gearOff = new Dictionary<Item, (Character, double)>();
            public readonly Dictionary<(Character, InvSlotType, string), double> gearSince = new Dictionary<(Character, InvSlotType, string), double>();
            public int gearRound = -1;
            public (Submarine Sub, double Since, bool Noted) gearBlind;
            public readonly HashSet<(IncidentKind, int, double)> unexplainedSaid = new HashSet<(IncidentKind, int, double)>();
            public int unexplained;
            public readonly List<Violation> violations = new List<Violation>();
            public readonly Dictionary<string, HashSet<string>> violated = new Dictionary<string, HashSet<string>>();
            public readonly Dictionary<string, (long Looked, long Inputs)> invariantTotals = new Dictionary<string, (long, long)>();
            public int invariantTicks;
            public double invariantsAt = double.NegativeInfinity;
            public readonly HashSet<Character> alive = new HashSet<Character>();
            public readonly HashSet<Character> down = new HashSet<Character>();
            public readonly HashSet<Hull> flooded = new HashSet<Hull>();
            public readonly HashSet<Item> fueled = new HashSet<Item>();
            public readonly Dictionary<Item, double> fuelOutSince = new Dictionary<Item, double>();
            public readonly List<(string Name, string Mechanism)> deaths = new List<(string, string)>();
            public int downs;
            public bool baseline = true;
            public readonly Dictionary<Character, (AIObjective Order, double Since, bool Checked)> orders = new Dictionary<Character, (AIObjective, double, bool)>();
            public readonly Dictionary<(Character Bot, Character Player, Entity Target), double> shared = new Dictionary<(Character, Character, Entity), double>();
            public bool startSaid = true;
            public bool endSaid = true;
            public double startedAt;
            public double nextTick;
            public int turn;
        }

        /// <summary>What the crew the mod acts for now keeps from round to round (<see cref="Crews"/>).</summary>
        private static SessionState Lasting => System.Runtime.CompilerServices.Unsafe.As<SessionState>(Crews.Now[SessionState.Slot]);

        /// <summary>One crew's, from load to unload.</summary>
        private sealed class SessionState : ModuleState
        {
            public const int Slot = 123;
            public readonly List<InvariantMonitor> Monitors = new List<InvariantMonitor>
            {
                new ClockOwnerMonitor(),
                new ProgressMonitor(),
                new PlayerFirstMonitor(),
                // 2.22.1 母港自主: I6 on the home targets (庫存有路), I9 and I10 (在家不閒, 留船值班),
                // I11 and I12 (有求必應, 不拿玩家的東西).
                new HomeStockMonitor(),
                new HomeIdleMonitor(),
                new SubWatchMonitor(),
                new RequestAnsweredMonitor(),
                new PlayerThingsMonitor(),
                // 2.22.8 (C0, SPEC-2.22.8 §3.10): I7 單一寫入者 (doors and the reactor; Outcomes.SingleWriter.cs).
                new SingleWriterMonitor(),
                // 2.23.0 (K2): I13 應變順序, the order of answers at home (Outcomes.StationDefence.cs).
                new ResponseOrderMonitor(),
            };
        }
    }
}
