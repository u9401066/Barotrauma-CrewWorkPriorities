using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The code for one other mod (2.22.2 §24): what its row of the table can't say (item roles from its own prefabs, a treatment
    /// fact, the station's machines). Made only while the mod is enabled. Core and feature code never name another mod; they ask the
    /// registries (lint R26).
    /// </summary>
    internal abstract class CodeAdapter
    {
        /// <summary>The mod's row of the table.</summary>
        protected readonly ModRow Row;

        protected CodeAdapter(ModRow row) { Row = row; }

        /// <summary>The row's key, which is the switch's name.</summary>
        public string Key => Row.Key;

        /// <summary>What holds whatever the switch says (nothing by default).</summary>
        public virtual void DeclareCore() { }

        /// <summary>Declares the mod's facts (its switch is on).</summary>
        public abstract void Declare(Facts facts);

        /// <summary>Its in-memory fixes and "未修" entries (none by default).</summary>
        public virtual IEnumerable<ContentFix> Fixes() => Enumerable.Empty<ContentFix>();

        /// <summary>
        /// Declares each of the mod's items' roles by what its definition is made of (<see cref="RoleOf"/>); returns how many
        /// items got one.
        /// </summary>
        protected static int DeclareRoles(Facts facts, IEnumerable<ItemPrefab> items)
        {
            int n = 0;
            foreach (var prefab in items)
            {
                var role = RoleOf(prefab);
                if (role == ItemRole.None) { continue; }
                facts.Role(prefab.Identifier, role);
                n++;
            }
            return n;
        }

        /// <summary>
        /// An item's roles by its definition's components and tags: a RangedWeapon or MeleeWeapon is a weapon, a Projectile
        /// (or the ammo tags vanilla's own items use) ammunition, a Wearable that changes damage armour (a diving suit when it
        /// is tagged diving gear), the medical tag medicine. APPROX: a mod that makes a tool out of a MeleeWeapon is a weapon here.
        /// </summary>
        internal static ItemRole RoleOf(ItemPrefab prefab)
        {
            if (prefab?.ConfigElement == null) { return ItemRole.None; }
            var role = ItemRole.None;
            foreach (var e in prefab.ConfigElement.Elements())
            {
                string name = e.Name.LocalName;
                if (name.Equals("RangedWeapon", StringComparison.OrdinalIgnoreCase) || name.Equals("MeleeWeapon", StringComparison.OrdinalIgnoreCase)) { role |= ItemRole.Weapon; }
                else if (name.Equals("Projectile", StringComparison.OrdinalIgnoreCase)) { role |= ItemRole.Ammunition; }
                else if (name.Equals("Wearable", StringComparison.OrdinalIgnoreCase) &&
                    e.Elements().Any(c => c.Name.LocalName.Equals("damagemodifier", StringComparison.OrdinalIgnoreCase)))
                {
                    role |= prefab.Tags.Contains(DivingTag) || prefab.Tags.Contains(DeepDivingTag) ? ItemRole.Suit : ItemRole.Armour;
                }
            }
            if (prefab.Tags.Contains(MedicalTag)) { role |= ItemRole.Medical; }
            if (prefab.Tags.Contains(AmmoTag) || prefab.Tags.Contains(RoundTag)) { role |= ItemRole.Ammunition; }
            return role;
        }

        private static readonly Identifier MedicalTag = "medical".ToIdentifier(), AmmoTag = "ammo".ToIdentifier(), RoundTag = "handheldammo".ToIdentifier(),
            DivingTag = "diving".ToIdentifier(), DeepDivingTag = "deepdiving".ToIdentifier();
    }
}
