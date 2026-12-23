using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Patients"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Patients
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 135;
            public readonly Dictionary<int, TreatTally> tallies = new Dictionary<int, TreatTally>();
            public Character memoBot;
            public WorkKey memoKey;
            public double memoAt = double.NaN;
            public Appraisal memo;
            public readonly Dictionary<(int Patient, int Other), (double Since, string Path)> twoSeen = new Dictionary<(int, int), (double, string)>();
            public readonly Dictionary<int, string> twoSaid = new Dictionary<int, string>();
            public int CaregiversWatched;
            public readonly HashSet<int> lostSaid = new HashSet<int>();
            public readonly Dictionary<Character, (double At, bool Critical)> missionCache = new Dictionary<Character, (double, bool)>();
            public readonly Dictionary<int, (Character Patient, WorkOffer Offer)> careOffers = new Dictionary<int, (Character, WorkOffer)>();
            public readonly Dictionary<Character, (double FreeSince, double TreatedAt, string Free, double FirstSeen)> nearWatch = new Dictionary<Character, (double, double, string, double)>();
            public readonly Dictionary<Character, (double Since, string Text)> orderWatch = new Dictionary<Character, (double, string)>();
            public readonly Dictionary<(int Bot, int Hull), double> coverSaid = new Dictionary<(int, int), double>();
            public bool basicSaid;
            public readonly Dictionary<Character, double> lifeUntil = new Dictionary<Character, double>();
        }
    }
}
