using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="CombatGear"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class CombatGear
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 32;
            public readonly Dictionary<(Character, int), double> guardWaits = new Dictionary<(Character, int), double>();
            public readonly HashSet<(Item, int)> guardSaid = new HashSet<(Item, int)>();
            public Counts counts = new Counts();
            public readonly HashSet<(Character, string, int)> said = new HashSet<(Character, string, int)>();
            public readonly Dictionary<(Character, string), double> refused = new Dictionary<(Character, string), double>();
            public readonly List<GearEvent> events = new List<GearEvent>();
            public bool t1;
            public bool t2;
            public bool t3;
            public double lastT2 = double.NegativeInfinity;
            public double lastT3 = double.NegativeInfinity;
            public double lastAny = double.NegativeInfinity;
            public string lingering;
            public double lastLinger = double.NegativeInfinity;
            public float craftEta = float.PositiveInfinity;
            public float alarmArrival = float.PositiveInfinity;
            public Submarine craft;
            public int fightId;
            public bool inFight;
            public readonly Dictionary<InvSlotType, List<Item>> pool = new Dictionary<InvSlotType, List<Item>>();
            public double poolAt = double.NegativeInfinity;
            public ThreatMix mix = ThreatMix.Everyday;
            public readonly System.Collections.Generic.Dictionary<GearRecord, RestoreStep> steps = new System.Collections.Generic.Dictionary<GearRecord, RestoreStep>();
            public readonly Dictionary<(Character, InvSlotType), GearRecord> records = new Dictionary<(Character, InvSlotType), GearRecord>();
            public readonly Dictionary<(Character, Item), double> skipped = new Dictionary<(Character, Item), double>();
            public readonly Dictionary<Character, (double At, bool Flap)> restored = new Dictionary<Character, (double, bool)>();
            public readonly HashSet<(Character, InvSlotType, int)> swapped = new HashSet<(Character, InvSlotType, int)>();
            public double nextUpdate;
            public float TestContact = -1f;
            public float TestQuiet = -1f;
            public int Round;
        }
    }
}
