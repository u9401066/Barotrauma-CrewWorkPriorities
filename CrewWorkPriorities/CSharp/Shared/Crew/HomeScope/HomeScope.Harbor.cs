using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Home &amp; Harbor's machinery, which no chooser touches: its workstations, pens and planters (every resource generator)
    /// fill and empty themselves (the dwellers' own jobs), and a pen keeps its food on the floor. CWP references no Home &amp;
    /// Harbor assembly, so they are known by their component types' names, cached per prefab; pens are the station's rooms
    /// with a creature generator in them, looked up again every half minute.
    /// </summary>
    internal static partial class HomeScope
    {
        /// <summary>The base type of every Home &amp; Harbor resource generator (WorkstationComponent, pens, planters...).</summary>
        private const string HarborMachineType = "ResourceGeneratorBaseComponent";
        /// <summary>A pen's generator: the room it stands in is a pen.</summary>
        private const string PenType = "CreatureResourceGeneratorComponent";
        private const double PenInterval = 30.0;

        /// <summary>What each prefab is: 0 nothing of Home &amp; Harbor's, 1 a machine, 2 a pen's generator.</summary>
        private static readonly Dictionary<ItemPrefab, byte> harborKinds = new Dictionary<ItemPrefab, byte>();
        private static readonly HashSet<Hull> pens = new HashSet<Hull>();
        private static double pensUntil;

        /// <summary>Round start: the station's pens are looked up again (the prefab kinds don't change).</summary>
        private static void ResetHarbor()
        {
            pens.Clear();
            pensUntil = 0;
        }

        /// <summary>A Home &amp; Harbor workstation, pen or planter (or a container inside one): never a place to store into or take from.</summary>
        internal static bool IsHarborMachine(Item item)
        {
            var root = item?.RootContainer ?? item;
            return root != null && (HarborKind(item) != 0 || HarborKind(root) != 0);
        }

        /// <summary>A room of our station with a pen in it: what lies there is the creatures' food, not tidying.</summary>
        internal static bool IsPen(Hull hull)
        {
            var station = Station;
            if (hull == null || station == null || hull.Submarine != station) { return false; }
            double now = Timing.TotalTime;
            if (now >= pensUntil)
            {
                pensUntil = now + PenInterval;
                pens.Clear();
                foreach (var item in Item.ItemList)
                {
                    if (!item.Removed && item.Submarine == station && item.CurrentHull != null && HarborKind(item) == 2) { pens.Add(item.CurrentHull); }
                }
            }
            return pens.Contains(hull);
        }

        /// <summary>The prefab's Home &amp; Harbor kind, by the names of its components' types and their base types.</summary>
        private static byte HarborKind(Item item)
        {
            if (item?.Prefab == null) { return 0; }
            if (harborKinds.TryGetValue(item.Prefab, out byte kind)) { return kind; }
            kind = 0;
            foreach (var component in item.Components)
            {
                var names = TypeChain(component.GetType());
                if (names.Contains(PenType)) { kind = 2; break; }
                if (IsHarborMachineType(names)) { kind = 1; }
            }
            harborKinds[item.Prefab] = kind;
            return kind;
        }

        /// <summary>A type's name and its base types' names.</summary>
        private static List<string> TypeChain(Type type)
        {
            var names = new List<string>();
            for (var t = type; t != null; t = t.BaseType) { names.Add(t.Name); }
            return names;
        }
    }
}
