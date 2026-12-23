using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="MedBrief"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class MedBrief
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 111;
            public readonly Dictionary<Character, string> lastText = new Dictionary<Character, string>();
            public readonly Dictionary<Character, (string Kind, string State, string Mission)> outsiders = new Dictionary<Character, (string, string, string)>();
            public double lastDeath = double.NegativeInfinity;
            public readonly Dictionary<Character, double> examLacking = new Dictionary<Character, double>();
            public List<Entry> looked;
            public Character lookedBy;
            public double lookedAt = double.NegativeInfinity;
            public double LongestStepMs;
            public int StepsOverCap;
            public string SlowestStep;
            public int StepsWithGc;
            public double overCapSaidAt = double.NegativeInfinity;
            public readonly Dictionary<Character, (double At, Character Medic, long Print, MedicalKnowledge.BriefInfo Info)> briefs = new Dictionary<Character, (double, Character, long, MedicalKnowledge.BriefInfo)>();
            public readonly Dictionary<Character, (string Key, string Detail, double At)> diagnosed = new Dictionary<Character, (string, string, double)>();
            public readonly HashSet<Identifier> missingSaid = new HashSet<Identifier>();
            public HashSet<Identifier> missingNow = new HashSet<Identifier>();
            public double missingAt = double.NegativeInfinity;
            public string lastKey = "";
            public double lastAt = double.NegativeInfinity;
            public double nextUpdate;
            public int reports;
            public int diagnoses;
            public readonly Dictionary<Character, (ISpatialEntity Place, double Since)> standby = new Dictionary<Character, (ISpatialEntity, double)>();
            public int standbys;
            public double standbyHold;
        }
    }
}
