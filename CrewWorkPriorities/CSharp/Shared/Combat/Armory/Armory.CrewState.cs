using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What <see cref="Armory"/> keeps for one crew (written by inspect.ps1 crews convert; the fields are described where they were declared).</summary>
    internal static partial class Armory
    {
        /// <summary>The state of the crew the mod acts for now (<see cref="Crews"/>).</summary>
        private static CrewState Mine => System.Runtime.CompilerServices.Unsafe.As<CrewState>(Crews.Now[CrewState.Slot]);

        /// <summary>One crew's, for a round.</summary>
        private sealed class CrewState : ModuleState
        {
            public const int Slot = 5;
            public readonly List<Item> roundsAboard = new List<Item>();
            public double roundsAt = double.NegativeInfinity;
            public readonly Dictionary<(Character, Item), bool> shut = new Dictionary<(Character, Item), bool>();
            public readonly Dictionary<ItemPrefab, (double Time, List<Item> Items)> ammoLists = new Dictionary<ItemPrefab, (double, List<Item>)>();
            public double supplyAt = double.NegativeInfinity;
            public readonly Dictionary<(ItemPrefab, Character), float> supplyCache = new Dictionary<(ItemPrefab, Character), float>();
            public readonly List<(Character bot, ArmEntry arm, AIObjectiveManager manager)> sortieAmmo = new List<(Character, ArmEntry, AIObjectiveManager)>();
            public int SortieTopUps;
            public bool lockedAnnounced;
            public readonly Dictionary<Character, Want> wants = new Dictionary<Character, Want>();
            public DrawCause cause;
            public double lastDraw = double.NegativeInfinity;
            public double lastAlarm = double.NegativeInfinity;
            public double lastReturn = double.NegativeInfinity;
            public bool flapped;
            public int drawn;
            public int calledOff;
            public int stayed;
            public readonly HashSet<Character> staySaid = new HashSet<Character>();
            public readonly Dictionary<(Character, Item), (double At, string Why)> lateCache = new Dictionary<(Character, Item), (double, string)>();
            public readonly Dictionary<Character, Handover> handovers = new Dictionary<Character, Handover>();
            public double nextRack;
            public Item rackWeapon;
            public Item rackRounds;
            public BoardJob rackJob;
            public AIObjectiveLoadRack rackTrip;
            public readonly Dictionary<Item, double> rackFailed = new Dictionary<Item, double>();
            public int racked;
            public int rackLoaded;
            public int rackDone;
            public readonly List<Item> looseList = new List<Item>();
            public double looseAt = double.NegativeInfinity;
            public double nextPlan;
            public double nextDeal;
            public DrawCause planned;
            public bool wasBoarded;
            public readonly Dictionary<Character, Pending> pending = new Dictionary<Character, Pending>();
            public readonly Dictionary<Item, Issue> issued = new Dictionary<Item, Issue>();
            public readonly Dictionary<(Character, Item), double> failed = new Dictionary<(Character, Item), double>();
            public readonly Dictionary<Character, AmmoState> ammo = new Dictionary<Character, AmmoState>();
            public readonly Dictionary<Character, string> shortfalls = new Dictionary<Character, string>();
            public readonly HashSet<Character> reported = new HashSet<Character>();
            public int SpareWeapons;
            public int LockedWeapons;
        }
    }
}
