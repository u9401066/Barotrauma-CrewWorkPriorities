using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Text;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Recovery"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Recovery
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 153;
            public int DoorsRestored;
            public int PlayerSkipped;
            public readonly List<(int Door, double At, double PlayerSince)> Restores = new List<(int, double, double)>();
            public readonly HashSet<int> skipped = new HashSet<int>();
            public readonly HashSet<Door> mayRestore = new HashSet<Door>();
            public readonly HashSet<int> published = new HashSet<int>();
            public readonly HashSet<int> doorSaid = new HashSet<int>();
            public readonly Dictionary<int, DoorJob> doorJobs = new Dictionary<int, DoorJob>();
            public readonly Dictionary<int, double> surveyFrom = new Dictionary<int, double>();
            public readonly Dictionary<int, double> extSince = new Dictionary<int, double>();
            public double suitsSince = double.NaN;
            public int suitsWant;
            public int reloadWant;
            public double reloadIdleSince = double.NaN;
            public int reloadWaived = -1;
            public double reloadProbedAt = double.NegativeInfinity;
            public readonly List<Hull> rooms = new List<Hull>();
            public readonly List<(int Key, IncidentState State)> live = new List<(int, IncidentState)>();
            public readonly List<Pump> pumps = new List<Pump>();
            public readonly List<(string Key, double At)> doneQueue = new List<(string, double)>();
            public readonly HashSet<int> surveyAsk = new HashSet<int>();
            public readonly HashSet<int> askNamed = new HashSet<int>();
            public double nextAsk;
            public readonly List<(double Start, double End)> spells = new List<(double, double)>();
            public readonly Dictionary<(RecoveryItemKind, int), (double Until, ItemProbe Probe)> reports = new Dictionary<(RecoveryItemKind, int), (double, ItemProbe)>();
        }
    }
}
