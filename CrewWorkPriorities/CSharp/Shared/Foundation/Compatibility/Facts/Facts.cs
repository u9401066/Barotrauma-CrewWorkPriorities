// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §24.2). Owner after fan-out: K1.
using Barotrauma;

namespace CrewWorkPriorities
{
    /// <summary>
    /// What one adapter declares through (2.22.2 §24.2): the registries' declarations, counted per adapter for its load line
    /// ("事實：只對自己用 1、物品角色 23").
    /// </summary>
    internal sealed class Facts
    {
        /// <summary>Treatment corrections declared.</summary>
        public int Treatments;
        /// <summary>Item roles declared.</summary>
        public int Roles;
        /// <summary>Hazard emitters declared.</summary>
        public int Emitters;
        /// <summary>Affliction aliases declared.</summary>
        public int Aliases;
        /// <summary>Capabilities declared.</summary>
        public int CapabilitiesDeclared;
        /// <summary>2.22.7 (§3.10): home facts declared (resident machine types, pen types, pest tags).</summary>
        public int Home;

        /// <summary>A bot uses the item only on itself.</summary>
        public void SelfOnly(Identifier item) { TreatmentFacts.DeclareSelfOnly(item); Treatments++; }

        /// <summary>A bot never uses the item for the affliction.</summary>
        public void NotFor(Identifier item, Identifier affliction) { TreatmentFacts.DeclareNotFor(item, affliction); Treatments++; }

        /// <summary>Bots don't use the item.</summary>
        public void Avoid(Identifier item) { TreatmentFacts.DeclareAvoid(item); Treatments++; }

        /// <summary>The item's roles.</summary>
        public void Role(Identifier item, ItemRole role) { ItemRoles.Declare(item, role); Roles++; }

        /// <summary>The identifier hurts whoever is near.</summary>
        public void Emitter(Identifier id, string hazard) { HazardEmitters.Declare(id, hazard); Emitters++; }

        /// <summary>The affliction's concept.</summary>
        public void Alias(Identifier affliction, Identifier concept) { AfflictionAliases.Declare(affliction, concept); Aliases++; }

        /// <summary>A capability of the content.</summary>
        public void Has(Capability c) { Capabilities.Declare(c); CapabilitiesDeclared++; }

        /// <summary>2.22.7 (§3.10): a component type of the home station's own machines (by class name).</summary>
        public void ResidentMachineType(string componentTypeName) { HomeFacts.ResidentMachineType(componentTypeName); Home++; }

        /// <summary>2.22.7 (§3.10): a pen generator's component type (by class name).</summary>
        public void PenType(string componentTypeName) { HomeFacts.PenType(componentTypeName); Home++; }

        /// <summary>2.22.7 (§3.10): a tag of the home station's vent pests.</summary>
        public void PestTag(Identifier tag) { HomeFacts.PestTag(tag); Home++; }

        /// <summary>Forgets every registry's declarations (before the adapters declare again).</summary>
        internal static void ClearAll()
        {
            TreatmentFacts.Clear();
            ItemRoles.Clear();
            HazardEmitters.Clear();
            AfflictionAliases.Clear();
            Capabilities.Clear();
            HomeFacts.Clear();
            HomeCatalog.Clear();
            HomeNeeds.Clear();
            VentFacts.Clear();
        }
    }
}
