using Barotrauma;
using System;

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
        /// <summary>What the requirement excludes although it carries an ammo tag (excludeditems=...).</summary>
        public Identifier[] AmmoExcluded = Array.Empty<Identifier>();
        public string AmmoSource = "無";
    }
}
