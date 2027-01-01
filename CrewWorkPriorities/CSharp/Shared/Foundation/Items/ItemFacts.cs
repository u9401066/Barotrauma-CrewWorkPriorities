using Barotrauma;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>What CWP knows an item is good for, read from its own definition (any content package).</summary>
    internal sealed class ItemFacts
    {
        public ItemPrefab Prefab;
        public string Package;
        /// <summary>Vanilla's treatment suitability by affliction id or type (what bots pick treatments by); nonzero only.</summary>
        public readonly Dictionary<Identifier, float> Treats = new Dictionary<Identifier, float>();
        /// <summary>Afflictions (buffs, resistances, side effects) using it puts on the target or the user, largest amount.</summary>
        public readonly Dictionary<Identifier, float> Grants = new Dictionary<Identifier, float>();
        /// <summary>Opiates and the like: using it risks an addiction or an overdose.</summary>
        public bool Addictive;
        /// <summary>Using it poisons (a venom, a toxin): never handed out as medicine.</summary>
        public bool Poisonous;
        /// <summary>Tool tags it carries that repairs or vanilla AI ask for (wrench, screwdriver, weldingequipment...).</summary>
        public readonly HashSet<Identifier> ToolTags = new HashSet<Identifier>();
        /// <summary>Signed hull work, quality per level, beam reach and maximum declared consumable draw per use.</summary>
        public float HullWork, HullQuality, BeamRange, SupplyDraw;
        public Identifier[] ToolInputs = System.Array.Empty<Identifier>();
        public bool PortableTool;
        /// <summary>A mining drill can detach ore without being an effective hull cutter.</summary>
        internal const float HullCutting = -0.3f;
        public WeaponInfo Weapon;
        /// <summary>Melee: damage per hit (stun counted as 20 a second), seconds between hits, reach; 0 when not melee.</summary>
        public float MeleeHit, MeleeReload, MeleeRange;
        /// <summary>Weapons this is ammo for.</summary>
        public readonly List<ItemPrefab> AmmoFor = new List<ItemPrefab>();
        public bool Diving, Oxygen, WeldingFuel, Battery, TurretAmmo, Recyclable, Container;
        /// <summary>
        /// 2.21.1: by itself it hurts whoever is near it (an Always, OnContained or OnNotContained effect on nearby characters
        /// that gives a harm: Enhanced Armaments' Ignis Latex Canister, tagged medical). Never medicine, whatever its tags say.
        /// </summary>
        public bool Emits;
        /// <summary>Bags: slots, general-purpose ones in full.</summary>
        public float BagSlots;

        public bool IsMedicine => !Emits && (Treats.Values.Any(v => v > 0f) || Grants.Count > 0 && Prefab.Tags.Contains(Medical));
        private static readonly Identifier Medical = "medical".ToIdentifier();

        /// <summary>How well it treats any of these afflictions (ids or types), the way vanilla sums id and type.</summary>
        public float Suitability(IReadOnlyCollection<AfflictionPrefab> afflictions) =>
            afflictions.Count == 0 ? 0f : afflictions.Max(a => Get(a.Identifier) + Get(a.AfflictionType));

        private float Get(Identifier id) => Treats.TryGetValue(id, out float v) ? v : 0f;
    }
}
