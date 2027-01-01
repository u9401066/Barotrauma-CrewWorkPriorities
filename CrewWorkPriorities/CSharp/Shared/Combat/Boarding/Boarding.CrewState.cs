using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Boarding"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Boarding
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 16;
            public readonly AssaultWatch brief = new AssaultWatch();
            public readonly Dictionary<Character, Kit> kits = new Dictionary<Character, Kit>();
            public readonly Dictionary<Character, (double At, bool Armed)> armed = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<int, double> overSince = new Dictionary<int, double>();
            public readonly HashSet<string> said = new HashSet<string>();
            public readonly Dictionary<WorkKey, (double Older, double Newer)> coverGrants = new Dictionary<WorkKey, (double, double)>();
            public readonly Dictionary<WorkKey, BoardLease> coverLast = new Dictionary<WorkKey, BoardLease>();
            public int CoverChurn;
            public string CoverChurnLast = "";
            public int TenureKept;
            public readonly HashSet<(BoardLease, Character)> tenureSeen = new HashSet<(BoardLease, Character)>();
            public int TenureReleased;
            public readonly Dictionary<Character, (double At, bool Yes)> guns = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<int, Cover> covers = new Dictionary<int, Cover>();
            public readonly Dictionary<int, Queue<(double At, float Vitality)>> samples = new Dictionary<int, Queue<(double, float)>>();
            public long tick;
            public double vesselAt = double.NaN;
            public double watchedAt = double.NaN;
            public int Grants;
        }

        internal static partial class Water
        {
            /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
            private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

            /// <summary>One crew's, for a round.</summary>
            private sealed class CrewState : ModuleState
            {
                public const int Slot = 17;
                public readonly List<Character> threats = new List<Character>();
                public float[] weight = new float[16];
                public float[] danger = new float[16];
                public Vector2[] where = new Vector2[16];
                public Hull[] hullOf = new Hull[16];
                public int[] counted = new int[16];
                public readonly List<Character> seen = new List<Character>();
                public readonly List<Character> foes = new List<Character>();
                public readonly int[] nearest = new int[3];
                public readonly float[] nearestD = new float[3];
                public long waterTick;
                public bool wasLive;
                public double LastTick = double.NaN;
                public double LiveSince = double.NaN;
                public int Covered;
                public int DeadLetters;
                public int Requests;
                public readonly Dictionary<int, (double At, bool Need)> notes = new Dictionary<int, (double, bool)>();
                public readonly HashSet<int> waterLeases = new HashSet<int>();
                public readonly Dictionary<string, int> reasons = new Dictionary<string, int>();
                public bool stayWas;
                public double stayOpenedAt = double.NegativeInfinity;
                public int Nobody;
                public readonly Dictionary<int, List<Character>> parties = new Dictionary<int, List<Character>>();
                public int leavingWhileShort = -1;
                public string sentWhileShort;
                public double shortSince = double.NaN;
                public readonly List<Hull> exits = new List<Hull>();
                public int spare;
                public int aboard;
                public double spareAt = double.NaN;
            }
        }
    }
}
