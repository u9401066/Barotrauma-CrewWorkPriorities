using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>What CWP knows about an item (from any content package) as a hand weapon.</summary>
    internal sealed class WeaponInfo
    {
        public ItemPrefab Prefab;
        /// <summary>Has a RangedWeapon/MeleeWeapon component (or was forced by a &lt;Weapon&gt; rule).</summary>
        public bool WeaponLike;
        public bool IsWeapon;
        /// <summary>Why a weapon-like item is never handed out.</summary>
        public string Excluded;
        public bool Ranged;
        public float Combat;
        /// <summary>Ranking value: combat priority unless overridden by &lt;Weapon score&gt;.</summary>
        public float Score;
        public Identifier[] Ammo = Array.Empty<Identifier>();
        /// <summary>2.26.2: the kinds of rounds a bot may carry for it (<see cref="Weapons.IsAmmoFor"/>).</summary>
        public readonly HashSet<ItemPrefab> Rounds = new HashSet<ItemPrefab>();
        /// <summary>Feed items whose declared slots carry actual projectiles, excluding direct rounds with a payload.</summary>
        public readonly HashSet<ItemPrefab> Magazines = new HashSet<ItemPrefab>();
        /// <summary>What the requirement excludes although it carries an ammo tag (excludeditems=...).</summary>
        public Identifier[] AmmoExcluded = Array.Empty<Identifier>();
        public string AmmoSource = "無";
        /// <summary>2.25.0: worn in peace, kept in the armory, never without being told, or a blade.</summary>
        public WeaponTier Tier;
        /// <summary>Why, and how doubtful that is (0 to 1).</summary>
        public string TierWhy = "";
        public float TierDoubt;
        /// <summary>What the tier was decided from.</summary>
        public WeaponTraits Traits;
        /// <summary>A magazine that goes in runs the gun's condition to 0 for a moment (<see cref="Weapons.Works"/>).</summary>
        public bool DipsOnReload;
    }
}
