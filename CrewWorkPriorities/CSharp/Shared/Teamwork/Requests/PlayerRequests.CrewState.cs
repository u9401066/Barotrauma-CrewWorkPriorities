using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="PlayerRequests"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 136;
            public List<MatchCandidate> candidates;
            public bool candidatesFolded;
            public readonly Dictionary<string, ItemPrefab> prefabsById = new Dictionary<string, ItemPrefab>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, int> reach = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public double reachAt = double.NegativeInfinity;
            public readonly Dictionary<Character, Client> orderClients = new Dictionary<Character, Client>();
            public readonly List<Request> book = new List<Request>();
            public readonly List<Load> loads = new List<Load>();
            public int serial;
            public readonly Dictionary<object, Selection> selections = new Dictionary<object, Selection>();
            public readonly Dictionary<(Character, uint), double> helped = new Dictionary<(Character, uint), double>();
            public readonly Dictionary<(Character, ItemPrefab), double> lackSaid = new Dictionary<(Character, ItemPrefab), double>();
            public int FabSelReceived;
            public int FabSelRefused;
            public readonly List<Item> prefabScratch = new List<Item>();
            public readonly List<RefusedPickUp> grabs = new List<RefusedPickUp>();
            public int RefusedPickUps;
            public double steppedAt = double.NegativeInfinity;
        }
    }
}
