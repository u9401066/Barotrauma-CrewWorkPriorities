using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="MedicalCrafting"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class MedicalCrafting
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 113;
            public readonly Dictionary<(Character, Identifier, Identifier), MedicineRequest> medicineRequests = new Dictionary<(Character, Identifier, Identifier), MedicineRequest>();
            public readonly Dictionary<(Character, Identifier, Identifier), double> declinedBatches = new Dictionary<(Character, Identifier, Identifier), double>();
            public readonly HashSet<Identifier> portWait = new HashSet<Identifier>();
            public bool normalWanted;
            public bool normalPatient;
            public FabricationRecipe normalRecipe;
            public DirectOrder direct;
            public string directNote;
            public List<Fabricator> boardFabs;
            public List<Deconstructor> boardDecons;
            public double idleUntil;
            public readonly Dictionary<Item, Left> expected = new Dictionary<Item, Left>();
            public readonly Dictionary<Item, double> sitting = new Dictionary<Item, double>();
            public readonly Dictionary<Item, double> leftAlone = new Dictionary<Item, double>();
            public int CrisisCrafts;
            public int CrisisWrong;
            public readonly Dictionary<Identifier, Look> looks = new Dictionary<Identifier, Look>();
            public readonly Dictionary<(FabricationRecipe, Character), (double Until, float Seconds)> craftTimes = new Dictionary<(FabricationRecipe, Character), (double, float)>();
            public readonly List<(Character Patient, Identifier Remedy)> blocks = new List<(Character, Identifier)>();
            public readonly Dictionary<Identifier, (Character Patient, double Until)> crisisBatches = new Dictionary<Identifier, (Character, double)>();
            public readonly Dictionary<(Character, Identifier), string> notOffered = new Dictionary<(Character, Identifier), string>();
            public List<Fabricator> crisisFabs;
            public List<Deconstructor> crisisDecons;
            public double machinesNext;
            public readonly List<BoardLease> crisisLeases = new List<BoardLease>();
            public Pass planPass;
            public double planPassAt;
            public readonly Dictionary<Identifier, (string Text, double At)> planTexts = new Dictionary<Identifier, (string, double)>();
            public readonly HashSet<Identifier> planWanted = new HashSet<Identifier>();
            public double planStepAt = double.NaN;
            public readonly Dictionary<Item, double> handled = new Dictionary<Item, double>();
            public SalvagePermit salvagePermit;
            public readonly Dictionary<Identifier, double> salvageRetry = new Dictionary<Identifier, double>();
            public readonly HashSet<Item> givenUp = new HashSet<Item>();
            public readonly HashSet<Identifier> barren = new HashSet<Identifier>();
            public double nextTrack;
            public readonly List<Identifier> surgeryMissing = new List<Identifier>();
            public readonly HashSet<(Character, Identifier)> surgeryFed = new HashSet<(Character, Identifier)>();
            public readonly Dictionary<Identifier, (Character Patient, double At, int Need)> surgeryWanted = new Dictionary<Identifier, (Character, double, int)>();
            public readonly List<int> surgeryMore = new List<int>();
            public Job job;
            public Character carrier;
            public double carrierUntil;
            public Batch ingredient;
            public readonly Dictionary<Identifier, double> skip = new Dictionary<Identifier, double>();
            public readonly Dictionary<Identifier, int> started = new Dictionary<Identifier, int>();
            public readonly Dictionary<Identifier, Batch> pending = new Dictionary<Identifier, Batch>();
            public readonly Dictionary<Identifier, string> lacks = new Dictionary<Identifier, string>();
            public double nextUpdate;
            public int made;
            public int failed;
            public int salvaged;
            public int collected;
            public string lastShort;
        }
    }
}
