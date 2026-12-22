// 2.23.0 K3 (SPEC-2.23.0 §3): what another mod says about dirt and vent nests, behind one seam. Its adapter fills it by
// reflection (Integrations/HomeAndHarbor); the cleaning and the nests only ask here, so no other mod's name is outside
// Integrations (lint R26). Empty: no vent can be infested and no room is due for cleaning, vanilla.
using Barotrauma;
using System;

namespace CrewWorkPriorities
{
    /// <summary>One vent as the other mod sees it now.</summary>
    internal readonly struct VentState
    {
        /// <summary>A nest is in it.</summary>
        public readonly bool Infested;
        /// <summary>How far the nest has grown (0 to 1; pests come at almost 1).</summary>
        public readonly float Progress;
        /// <summary>It can be infested (not in a wet room, not ruled out by its tags).</summary>
        public readonly bool CanBe;
        /// <summary>Progress lost per point of fire damage.</summary>
        public readonly float PerDamage;
        /// <summary>Seconds a nest takes to grow to 1.</summary>
        public readonly float GrowSeconds;

        /// <summary>A vent's state.</summary>
        public VentState(bool infested, float progress, bool canBe, float perDamage, float growSeconds)
        {
            Infested = infested;
            Progress = progress;
            CanBe = canBe;
            PerDamage = perDamage;
            GrowSeconds = growSeconds;
        }
    }

    /// <summary>The infestation rule of a room (compiled into the other mod; the numbers are its adapter's).</summary>
    internal readonly struct DirtRule
    {
        /// <summary>The dirt from which a vent may be infested on arrival, in a room without furniture or a workstation.</summary>
        public readonly float Open;
        /// <summary>The same in a room with furniture or a workstation.</summary>
        public readonly float Furnished;
        /// <summary>What one stain (a decal) adds to the mean dirtiness.</summary>
        public readonly float PerStain;

        /// <summary>The rule.</summary>
        public DirtRule(float open, float furnished, float perStain)
        {
            Open = open;
            Furnished = furnished;
            PerStain = perStain;
        }
    }

    /// <summary>What the loaded content says about dirt and vent nests (declared by an adapter; empty without one).</summary>
    internal static class VentFacts
    {
        /// <summary>The infestation rule (null: this content has none, nobody cleans).</summary>
        internal static DirtRule? Rule { get; private set; }

        /// <summary>Reads one vent (null: not a vent that can hold a nest).</summary>
        private static Func<Item, VentState?> read;
        /// <summary>The item makes its room a furnished one (the higher threshold).</summary>
        private static Func<Item, bool> furnishes;

        /// <summary>An adapter declares its rule and its readers.</summary>
        internal static void Declare(DirtRule rule, Func<Item, VentState?> readVent, Func<Item, bool> furnishesRoom)
        {
            Rule = rule;
            read = readVent;
            furnishes = furnishesRoom;
        }

        /// <summary>The vent's state now (null: not such a vent, or no adapter).</summary>
        internal static VentState? Read(Item item) => read == null || item == null || item.Removed ? null : read(item);

        /// <summary>The item is furniture or a workstation for the rule.</summary>
        internal static bool Furnishes(Item item) => furnishes != null && item != null && furnishes(item);

        /// <summary>Forgets the declaration (before the adapters declare again).</summary>
        internal static void Clear()
        {
            Rule = null;
            read = null;
            furnishes = null;
        }
    }
}
