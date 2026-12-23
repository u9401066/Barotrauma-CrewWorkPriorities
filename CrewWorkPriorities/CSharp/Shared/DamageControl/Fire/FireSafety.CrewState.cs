using Barotrauma;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using FarseerPhysics;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="FireSafety"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class FireSafety
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 67;
            public readonly HashSet<Hull> containedArea = new HashSet<Hull>();
            public readonly Dictionary<Character, double> stayNotes = new Dictionary<Character, double>();
            public int evacuated;
            public readonly Dictionary<Character, (double At, float K)> burnFactors = new Dictionary<Character, (double, float)>();
            public Spray spray;
            public double sprayAt = double.NegativeInfinity;
            public readonly Dictionary<Character, (TouchVerdict Held, TouchVerdict Pending, double Since, double Last)> settled = new Dictionary<Character, (TouchVerdict, TouchVerdict, double, double)>();
            public readonly Dictionary<Character, (double At, TouchVerdict Verdict, bool Fresh)> touchNotes = new Dictionary<Character, (double, TouchVerdict, bool)>();
            public readonly Dictionary<Character, (double At, bool Ok, float Seconds, bool Fire, double Noted)> crossings = new Dictionary<Character, (double, bool, float, bool, double)>();
            public readonly Dictionary<Hull, Room> rooms = new Dictionary<Hull, Room>();
            public readonly HashSet<Hull> containing = new HashSet<Hull>();
            public readonly Dictionary<(Character, Hull), (double At, string Why)> checks = new Dictionary<(Character, Hull), (double, string)>();
            public readonly Dictionary<(Character, Hull), double> refusedAt = new Dictionary<(Character, Hull), double>();
            public readonly HashSet<Hull> reachedRooms = new HashSet<Hull>();
            public readonly Dictionary<Character, Spot> spots = new Dictionary<Character, Spot>();
            public readonly Dictionary<Hull, (string Kind, int Sprayers, int Target, int Cap, double SprayedFor)> verdicts = new Dictionary<Hull, (string, int, int, int, double)>();
            public int flips;
            public readonly Dictionary<Character, State> states = new Dictionary<Character, State>();
            public readonly HashSet<Character> leaving = new HashSet<Character>();
            public readonly Dictionary<(Character, FireSource), (double At, bool Ok)> reaches = new Dictionary<(Character, FireSource), (double, bool)>();
            public readonly List<FireSource> fires = new List<FireSource>();
            public double firesAt = double.NegativeInfinity;
            public int escapes;
            public int refusals;
            public int touches;
            public int holds;
        }
    }
}
