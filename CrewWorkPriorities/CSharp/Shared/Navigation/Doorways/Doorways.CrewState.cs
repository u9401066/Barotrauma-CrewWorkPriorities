using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Doorways"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Doorways
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 50;
            public readonly Dictionary<EntityPair, int> sides = new Dictionary<EntityPair, int>();
            public readonly Dictionary<EntityPair, double> passed = new Dictionary<EntityPair, double>();
            public readonly Dictionary<Character, Passage> behind = new Dictionary<Character, Passage>();
            public readonly Dictionary<Character, double> nextLook = new Dictionary<Character, double>();
            public readonly List<Door> narrow = new List<Door>();
            public double nextNarrow;
            public int closedBehind;
            public readonly Dictionary<Character, (Door Door, double Since, double Next)> caught = new Dictionary<Character, (Door, double, double)>();
            public readonly Dictionary<Door, bool> openable = new Dictionary<Door, bool>();
            public readonly Dictionary<(Door, Character), (double Since, double Last)> sensorWait = new Dictionary<(Door, Character), (double, double)>();
            public double closeNowUntil;
            public int CrewOpenedClosed;
            public readonly Dictionary<Door, Hull[]> buttonHulls = new Dictionary<Door, Hull[]>();
            public readonly Dictionary<Door, (Character By, int Side, double At)> opened = new Dictionary<Door, (Character, int, double)>();
            public readonly Dictionary<Door, double> waitSince = new Dictionary<Door, double>();
            public readonly Dictionary<Item, Door> buttonDoors = new Dictionary<Item, Door>();
            public readonly Dictionary<Door, double> notes = new Dictionary<Door, double>();
            public int held;
            public int wrongButton;
            public int seaDoor;
            public int tooFar;
            public int redirected;
            public int wedged;
            public readonly Dictionary<Door, List<Item>> doorButtons = new Dictionary<Door, List<Item>>();
            public int Changes;
            public bool Trace;
            public readonly Dictionary<Door, double> unusedSince = new Dictionary<Door, double>();
            public readonly Dictionary<Door, Job> jobs = new Dictionary<Door, Job>();
            public readonly Dictionary<Door, double> cooldown = new Dictionary<Door, double>();
            public double nextUpdate;
            public int closed;
            public int failed;
        }
    }
}
