using Barotrauma;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How a profile takes part in the boarding response.</summary>
    internal sealed class ArmEntry
    {
        /// <summary>Lower rank is armed first; ties go to the higher weapons skill.</summary>
        public int Rank = 5;
        /// <summary>Optional ids/tags filter; empty = any recognised weapon, best combat value first.</summary>
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool PreferList;
        /// <summary>Spare magazines/stacks to carry besides what is loaded.</summary>
        public int Ammo = 1;
        public float Priority = Config.DefaultArmPriority;
        public bool Keep;

        public int IndexOf(Item item) => Array.FindIndex(Items, id => item.Prefab.Identifier == id || item.HasTag(id));

        public override string ToString() =>
            $"順位={Rank} 武器={(Items.Length == 0 ? "自動辨識" : string.Join(",", Items))}{(PreferList ? "(依清單順序)" : "")} 備彈={Ammo} p={Priority:0.#}{(Keep ? " 不歸還" : "")}";
    }

    /// <summary>Manual mapping for weapons the automatic recognition gets wrong (mostly modded ones).</summary>
    internal sealed class WeaponRule
    {
        public Identifier[] Items = Array.Empty<Identifier>();
        public bool? Include;
        public float? Score;
        public Identifier[] Ammo;
        /// <summary>2.25.0: the tier, in place of the one read from the definition.</summary>
        public WeaponTier? Tier;

        public bool Matches(ItemPrefab prefab) => Items.Any(id => prefab.Identifier == id || prefab.Tags.Contains(id));
    }
}
