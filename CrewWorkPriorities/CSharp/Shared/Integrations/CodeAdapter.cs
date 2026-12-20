using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// A code adapter (2.22.2 §24): detects as its integration.xml says (<see cref="DataAdapter"/>) and declares what only code
    /// can work out (item roles from the mod's own prefabs, Neurotrauma's capabilities, a treatment fact).
    /// </summary>
    internal abstract class CodeAdapter : IIntegration
    {
        /// <summary>The adapter's data (detection, name, owns).</summary>
        protected readonly DataAdapter Data;

        /// <summary>Wraps the adapter read from its integration.xml.</summary>
        protected CodeAdapter(DataAdapter data) { Data = data; }

        /// <summary>The switch name and folder key.</summary>
        public string Key => Data.Key;

        /// <summary>As the data says (package names, workshop ids, DLC app id).</summary>
        public Detection Detect() => Data.Detect();

        /// <summary>Declares the mod's facts (called only when detected and switched on).</summary>
        public abstract void Declare(Facts facts);

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.10, D-10.11): declares what the mod's own loaded code brings, at every load and whatever
        /// its &lt;Integrations&gt; switch says (the switch turns off only the adapter's extras). Nothing by default.
        /// </summary>
        public virtual void DeclareCore(Facts facts) { }

        /// <summary>Its in-memory fixes and "未修" entries (none by default).</summary>
        public virtual IEnumerable<ContentFix> Fixes() => Enumerable.Empty<ContentFix>();

        /// <summary>The item prefabs the detected package defines (empty when it isn't enabled).</summary>
        protected IEnumerable<ItemPrefab> OwnItems()
        {
            var found = Data.Detect();
            return found.Found ? Detection.ItemsOf(found.Name) : Enumerable.Empty<ItemPrefab>();
        }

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
