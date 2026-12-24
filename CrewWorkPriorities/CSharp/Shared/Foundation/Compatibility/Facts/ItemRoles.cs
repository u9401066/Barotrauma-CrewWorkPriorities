// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1 (filled by the adapters; K3's boarding and K4's
// salvage read Of). Empty: every item answers None, as on the base.
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What another mod's item is for, as its adapter declares it.</summary>
    [Flags]
    internal enum ItemRole
    {
        /// <summary>Nothing declared.</summary>
        None = 0,
        /// <summary>Body armour or a helmet.</summary>
        Armour = 1,
        /// <summary>A weapon.</summary>
        Weapon = 2,
        /// <summary>Ammunition.</summary>
        Ammunition = 4,
        /// <summary>Medicine or a medical tool.</summary>
        Medical = 8,
        /// <summary>A diving suit.</summary>
        Suit = 16,
        /// <summary>Something valuable.</summary>
        Valuable = 32,
        /// <summary>A tool.</summary>
        Tool = 64,
    }

    /// <summary>The item roles every adapter declared (2.22.2 §24.2).</summary>
    internal static class ItemRoles
    {
        /// <summary>The declared roles by item identifier.</summary>
        private static readonly Dictionary<Identifier, ItemRole> roles = new Dictionary<Identifier, ItemRole>();

        /// <summary>The roles declared for the item (None: none).</summary>
        public static ItemRole Of(Identifier item) => roles.TryGetValue(item, out var r) ? r : ItemRole.None;

        /// <summary>Declares roles for an item (adds to what is there).</summary>
        internal static void Declare(Identifier item, ItemRole role) => roles[item] = Of(item) | role;

        /// <summary>2.27.0 (M14): the item is this and nothing else (the player's own correction).</summary>
        internal static void Set(Identifier item, ItemRole role) => roles[item] = role;

        /// <summary>How many items have a role.</summary>
        public static int Count => roles.Count;

        /// <summary>Forgets every declaration (before the adapters declare again).</summary>
        internal static void Clear() => roles.Clear();
    }
}
