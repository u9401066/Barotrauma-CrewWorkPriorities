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
        /// <summary>Kinds of home facts declared (the device catalog, the vents, the station's needs).</summary>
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
