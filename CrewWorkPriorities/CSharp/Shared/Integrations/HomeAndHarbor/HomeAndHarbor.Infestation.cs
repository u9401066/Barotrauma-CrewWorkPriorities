// 2.23.0 K3 (SPEC-2.23.0 §3): the infestation reader. Facts read from HomeAndHarborServer.dll and the DLC's content (REFERENCES
// R230, R231), names and numbers only, nothing copied:
// - its InfestVents runs once when a round starts in a station the players own, after a visit at least one world step ago: a
//   vent of the station (not of a docked sub: vanilla's GetItems leaves out connected subs of another type) may be infested when
//   its room's mean dirtiness + stains / 20 is at least 0.2, or 0.5 with furniture or a workstation in the room; the chance is
//   steps / 5 x that sum (halved there). Under 4 modules none, up to 10 one, above 10 two, the nests already there counted;
// - its component InfestableVentComponent (put on every item tagged vent by ItemExtensions.xml: multiplier 0.01, growth 60 s,
//   a pest every 45 s from progress 0.95 on, 10 per vent, 40 in all) loses FireDamage x multiplier per second under a repair
//   tool, and 0.1 per second to a fire; below 0 the nest is gone.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>2.23.0 (K3): the vents' nests, read by reflection, and the infestation rule's numbers.</summary>
    internal sealed partial class HomeAndHarbor
    {
        /// <summary>The component of a vent that can hold a nest.</summary>
        private const string VentComponent = "InfestableVentComponent";
        /// <summary>A workstation's component: its room has the higher threshold.</summary>
        internal const string Workstation = "WorkstationComponent";
        /// <summary>The dirt from which a vent may be infested, in a plain room and in one with furniture or a workstation, and a stain's share.</summary>
        private static readonly DirtRule Dirt = new DirtRule(0.2f, 0.5f, 1f / 20f);
        /// <summary>The tag its rule asks for besides the workstations.</summary>
        private static readonly Identifier Furniture = "furniture".ToIdentifier();

        /// <summary>The component's readers, found once from the first vent seen.</summary>
        private sealed class VentReader
        {
            /// <summary>The component type the readers belong to.</summary>
            public Type Type;
            /// <summary>Whether a nest is in it, and whether one can be.</summary>
            public PropertyInfo Infested, CanBe;
            /// <summary>The nest's progress, what a point of fire damage takes off it, and its growth time.</summary>
            public PropertyInfo Progress, PerDamage, Grow;
            /// <summary>Every reader was found.</summary>
            public bool Ok => Infested != null && CanBe != null && Progress != null && PerDamage != null && Grow != null;
        }

        /// <summary>The readers (null until a vent was seen).</summary>
        private static VentReader reader;
        /// <summary>Whether an item prefab carries the component (looked at once per prefab).</summary>
        private static readonly Dictionary<ItemPrefab, bool> ventPrefabs = new Dictionary<ItemPrefab, bool>();
        /// <summary>Whether an item prefab is a workstation (looked at once per prefab).</summary>
        private static readonly Dictionary<ItemPrefab, bool> workstations = new Dictionary<ItemPrefab, bool>();

        /// <summary>Declares the rule and the readers (with the DLC enabled; from the constructor, after the facts were cleared).</summary>
        private static void DeclareInfestation()
        {
            ventPrefabs.Clear();
            workstations.Clear();
            VentFacts.Declare(Dirt, ReadVent, item => item.HasTag(Furniture) || IsWorkstation(item));
        }

        /// <summary>The item is a workstation (the component or one derived from it; pens and planters are not), looked at once per prefab.</summary>
        private static bool IsWorkstation(Item item)
        {
            if (item.Prefab == null) { return false; }
            if (workstations.TryGetValue(item.Prefab, out bool known)) { return known; }
            bool found = false;
            foreach (var component in item.Components)
            {
                for (var t = component.GetType(); t != null && !found; t = t.BaseType) { found = t.Name == Workstation; }
                if (found) { break; }
            }
            return workstations[item.Prefab] = found;
        }

        /// <summary>One vent's state (null: no such component, or its members changed: said once, then the nests stay the players').</summary>
        private static VentState? ReadVent(Item item)
        {
            if (item.Prefab == null || (ventPrefabs.TryGetValue(item.Prefab, out bool has) && !has)) { return null; }
            var component = VentOf(item);
            ventPrefabs[item.Prefab] = component != null;
            if (component == null) { return null; }
            var r = ReaderFor(component.GetType());
            if (!r.Ok) { return null; }
            return new VentState((bool)r.Infested.GetValue(component), (float)r.Progress.GetValue(component), (bool)r.CanBe.GetValue(component),
                (float)r.PerDamage.GetValue(component), (float)r.Grow.GetValue(component));
        }

        /// <summary>The item's nest component (null: none).</summary>
        private static ItemComponent VentOf(Item item)
        {
            foreach (var component in item.Components)
            {
                if (component.GetType().Name == VentComponent) { return component; }
            }
            return null;
        }

        /// <summary>The readers of the component type, found once; a missing or retyped member is one line and switches the reading off.</summary>
        private static VentReader ReaderFor(Type type)
        {
            if (reader != null && reader.Type == type) { return reader; }
            PropertyInfo Get(string name, Type of) => type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is PropertyInfo p && p.PropertyType == of ? p : null;
            reader = new VentReader
            {
                Type = type,
                Infested = Get("IsInfested", typeof(bool)),
                CanBe = Get("CanBeInfested", typeof(bool)),
                Progress = Get("InfestationProgress", typeof(float)),
                PerDamage = Get("InfestationDamageMultiplier", typeof(float)),
                Grow = Get("InfestationDelay", typeof(float)),
            };
            if (!reader.Ok) { Log.Problem(LogArea.Safety, "[CWP 整合] Home & Harbor 的通風口蟲巢讀不到（DLC 改版了？）：bot 不清蟲巢，也不為蟲巢打掃"); }
            return reader;
        }
    }
}
