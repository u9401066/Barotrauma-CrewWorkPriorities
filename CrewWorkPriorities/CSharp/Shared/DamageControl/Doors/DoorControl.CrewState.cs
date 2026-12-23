using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="DoorControl"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class DoorControl
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 46;
            public readonly Dictionary<Door, BoardLease> boardLeases = new Dictionary<Door, BoardLease>();
            public readonly Dictionary<Door, Character> shutBy = new Dictionary<Door, Character>();
            public readonly Dictionary<Door, SteeringPath> shutPath = new Dictionary<Door, SteeringPath>();
            public readonly Dictionary<Door, int> shutSide = new Dictionary<Door, int>();
            public readonly HashSet<Door> pressureShut = new HashSet<Door>();
            public readonly Dictionary<Door, double> reopenSaid = new Dictionary<Door, double>();
            public readonly Dictionary<(object, string), double> fireNotes = new Dictionary<(object, string), double>();
            public readonly Dictionary<Door, double> doorsInFlames = new Dictionary<Door, double>();
            public readonly Dictionary<Door, double> doorsCutOff = new Dictionary<Door, double>();
            public readonly ClaimBook book = new ClaimBook(WorkKind.DoorJob, Dropped); // R36 kept doorboard 2.22.10
            public readonly Dictionary<Door, ShutRecord> shutLog = new Dictionary<Door, ShutRecord>();
            public readonly Dictionary<Door, Job> jobs = new Dictionary<Door, Job>();
            public readonly Dictionary<Door, double> cooldown = new Dictionary<Door, double>();
            public readonly HashSet<Door> shut = new HashSet<Door>();
            public readonly Dictionary<Door, (bool Works, double At)> handWorked = new Dictionary<Door, (bool, double)>();
            public int Unreached;
        }
    }
}
