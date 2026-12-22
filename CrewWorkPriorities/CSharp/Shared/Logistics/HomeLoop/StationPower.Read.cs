// 2.23.0 K1 (SPEC-2.23.0 §1): reading the station's power from vanilla's own grids (Powered.Grids and each device's draw, as
// UpdatePower left them this frame; Ref R212). Grids a relay joins count as one group; groups a battery joins (its input on one,
// its output on another) as one system, because a generator behind a battery feeds what is after it. APPROX: what a battery lets
// through is not limited to its recharge rate here. A docked sub's grid is part of the system when the port passes power.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station's power systems read from the live grids.</summary>
    internal static partial class StationPower
    {
        /// <summary>One power system touching our station, and its verdict.</summary>
        internal sealed class PowerSystem
        {
            /// <summary>The numbers.</summary>
            public PowerFacts Facts;
            /// <summary>The verdict, and the kW missing.</summary>
            public PowerVerdict Verdict;
            public float ShortKw;
            /// <summary>The sources without fuel, broken or stopped, without a wire; and the batteries and loads without a wire.</summary>
            public readonly List<Item> Dry = new List<Item>(), Down = new List<Item>(), Loose = new List<Item>();
            /// <summary>What the devices draw, by name (the ones that may be switched off for a while).</summary>
            public readonly Dictionary<string, (float Kw, int Count)> Optional = new Dictionary<string, (float, int)>();
            /// <summary>Every load on it, to know whether a starved one is here.</summary>
            public readonly HashSet<Item> Loads = new HashSet<Item>();
            /// <summary>One of its devices is on our station, and one of them matters (a source, a battery, an important load).</summary>
            public bool AtStation, Matters;
            /// <summary>Its devices are wired together, with no source or battery on it, while the station has one elsewhere.</summary>
            public bool Cut;
            /// <summary>The trouble and its remedy in words, made once per reading (<see cref="Full"/>).</summary>
            public string Text;
        }

        /// <summary>One group of grids (joined by relays) while reading.</summary>
        private sealed class Group
        {
            /// <summary>Its parent in the relay join, and in the battery join (itself: a root).</summary>
            public Group Wire, System;
            /// <summary>What it gives, its devices draw and its batteries draw (kW).</summary>
            public float Running, Load, Recharge;
        }

        /// <summary>The groups by vanilla's grid (this read only).</summary>
        private static readonly Dictionary<GridInfo, Group> groups = new Dictionary<GridInfo, Group>();
        /// <summary>The systems by their root group (this read only).</summary>
        private static readonly Dictionary<Group, PowerSystem> systems = new Dictionary<Group, PowerSystem>();

        /// <summary>The systems our station has a part in, the worst first; what has no grid at all goes to the biggest.</summary>
        private static List<PowerSystem> Read(Submarine station)
        {
            groups.Clear();
            systems.Clear();
            foreach (var p in Powered.PoweredList) { Join(p); }
            var lost = new PowerSystem { AtStation = true };
            foreach (var p in Powered.PoweredList) { Count(p, station, lost); }
            foreach (var g in groups.Values)
            {
                if (Root(g) == g && PowerBook.Crowded(g.Running, g.Load, g.Recharge)) { SystemOf(g).Facts.Crowded = true; }
            }
            var list = systems.Values.Where(s => s.AtStation && s.Matters).OrderByDescending(s => s.Facts.Load).ToList();
            if (lost.Dry.Count + lost.Down.Count + lost.Loose.Count + lost.Loads.Count > 0)
            {
                if (list.Count == 0) { list.Add(lost); }
                else { Merge(list[0], lost); }
            }
            foreach (var s in list)
            {
                s.Verdict = PowerBook.Judge(s.Facts, out s.ShortKw);
                if (s.Verdict != PowerVerdict.Undersized || Sources(s) > 0f || s.Facts.Stored > 0f || !list.Any(o => Sources(o) > 0f)) { continue; }
                (s.Cut, s.Verdict, s.ShortKw) = (true, PowerVerdict.Unwired, 0f);
            }
            groups.Clear();
            systems.Clear();
            return list.OrderByDescending(s => PowerBook.Above(s.Facts.Load, s.Facts.Running)).ThenByDescending(s => (int)s.Verdict).ThenByDescending(s => s.ShortKw).ToList();
        }

        /// <summary>
        /// What the sources wired to <paramref name="grid"/> give at most now and what it draws, charging included (kW), by the same
        /// count as the verdicts: the wiring help's overload check (PowerWiring.Headroom). A battery is no source here. False: no grid.
        /// </summary>
        internal static bool Capacity(GridInfo grid, out float running, out float draw)
        {
            running = draw = 0f;
            if (grid == null) { return false; }
            groups.Clear();
            systems.Clear();
            foreach (var p in Powered.PoweredList) { Join(p); }
            var lost = new PowerSystem();
            foreach (var p in Powered.PoweredList) { Count(p, null, lost); }
            var g = Root(GroupOf(grid));
            (running, draw) = (g.Running, g.Load + g.Recharge);
            groups.Clear();
            systems.Clear();
            return true;
        }

        /// <summary>What every source on it would give together (kW).</summary>
        private static float Sources(PowerSystem s) => s.Facts.Running + s.Facts.Dry + s.Facts.Down + s.Facts.Loose;

        /// <summary>A relay that passes power joins its grids into one group, a working battery its two sides into one system.</summary>
        private static void Join(Powered p)
        {
            var item = p?.Item;
            if (item == null || item.Removed || item.Condition <= 0f || item.Connections == null) { return; }
            bool relay = p is RelayComponent r && r.IsOn && r.CanTransfer;
            if (!relay && p is not PowerContainer) { return; }
            Group first = null;
            foreach (var c in item.Connections)
            {
                if (!c.IsPower || c.Grid == null) { continue; }
                var g = GroupOf(c.Grid);
                if (first == null) { first = g; continue; }
                if (relay)
                {
                    var (a, b) = (Root(first), Root(g));
                    if (a != b) { b.Wire = a; }
                }
                var (x, y) = (SystemRoot(first), SystemRoot(g));
                if (x != y) { y.System = x; }
            }
        }

        /// <summary>One powered component into the numbers: a source, a battery, or a device (junctions and relays only pass power on).</summary>
        private static void Count(Powered p, Submarine station, PowerSystem lost)
        {
            var item = p?.Item;
            if (item == null || item.Removed || item.Submarine == null || item.Connections == null || p is PowerTransfer) { return; }
            var (input, output) = Ports(item);
            if (input == null && output == null) { return; }
            bool ours = item.Submarine == station && !WorldState.IsDecor(item) && !item.NonInteractable;
            bool wired = (input != null && input.Recipients.Count > 0) || (output != null && output.Recipients.Count > 0);
            if (p is Reactor || (p is PowerContainer && DamageControl.IsFuelGenerator(item)))
            {
                if (output?.Grid == null && !ours) { return; }
                Source(item, p, wired, output?.Grid == null ? null : GroupOf(output.Grid), ours, lost);
                return;
            }
            if (!wired)
            {
                // A device nobody connected: a battery, or a load that matters (lamps and decoration don't).
                if (!ours || (p is not PowerContainer && (!DamageControl.IsImportantLoad(p) || p.PowerConsumption <= 0f)) || lost.Loose.Contains(item)) { return; }
                lost.Loose.Add(item);
                lost.Facts.LooseDevices++;
                return;
            }
            var grid = input?.Grid ?? output?.Grid;
            if (grid == null) { return; }
            var system = SystemOf(GroupOf(grid));
            system.AtStation |= item.Submarine == station;
            system.Matters |= ours && (p is PowerContainer || DamageControl.IsImportantLoad(p));
            if (p is PowerContainer pc)
            {
                system.Facts.Stored += pc.Charge;
                if (input?.Grid == null) { return; }
                system.Facts.Recharge += pc.CurrPowerConsumption;
                Root(GroupOf(input.Grid)).Recharge += pc.CurrPowerConsumption;
                return;
            }
            if (input?.Grid == null || p.CurrPowerConsumption <= 0f) { return; }
            float draw = p.CurrPowerConsumption;
            system.Facts.Load += draw;
            Root(GroupOf(input.Grid)).Load += draw;
            system.Loads.Add(item);
            if (p is OxygenGenerator or Pump or Steering || !ours) { return; }
            system.Optional.TryGetValue(item.Name, out var had);
            system.Optional[item.Name] = (had.Kw + draw, had.Count + 1);
        }

        /// <summary>
        /// A reactor or fuel generator: running, out of fuel, broken or stopped, or not wired. The docked sub's counts too (the
        /// station's own named first), but its reactor being off is a trouble only while the power doesn't reach.
        /// </summary>
        private static void Source(Item item, Powered p, bool wired, Group group, bool ours, PowerSystem lost)
        {
            float kw = p is Reactor r ? r.MaxPowerOutput : ((PowerContainer)p).MaxOutPut;
            var system = group == null ? lost : SystemOf(group);
            system.AtStation |= ours;
            system.Matters |= ours;
            if (!wired)
            {
                system.Facts.Loose += kw;
                system.Facts.LooseCount++;
                system.Loose.Add(item);
            }
            else if (item.Condition > 0f && !HasFuel(item, p))
            {
                system.Facts.Dry += kw;
                system.Facts.DryCount += ours ? 1 : 0;
                system.Dry.Insert(ours ? 0 : system.Dry.Count, item);
            }
            else if (item.Condition <= 0f || !Gives(p))
            {
                system.Facts.Down += kw;
                system.Facts.DownCount += ours ? 1 : 0;
                system.Down.Insert(ours ? 0 : system.Down.Count, item);
            }
            else
            {
                system.Facts.Running += kw;
                if (group != null) { Root(group).Running += kw; }
            }
        }

        /// <summary>There is something to burn: rods with fuel, or anything not used up in the generator's slot.</summary>
        private static bool HasFuel(Item item, Powered p) =>
            p is Reactor r ? r.AvailableFuel > 0f
                : item.GetComponents<ItemContainer>().Any(c => c.Inventory != null && c.Inventory.AllItems.Any(i => !i.Removed && i.Condition > 0f));

        /// <summary>Fuelled and whole, it can give power now (a generator in water, without air or switched off by its input can't).</summary>
        private static bool Gives(Powered p) => p is Reactor r ? r.PowerOn : p is PowerContainer pc && !pc.OutputDisabled && pc.Charge > 1f;

        /// <summary>The item's power input and output (a fuel generator and a reactor have an output only).</summary>
        private static (Connection In, Connection Out) Ports(Item item)
        {
            Connection input = null, output = null;
            foreach (var c in item.Connections)
            {
                if (!c.IsPower) { continue; }
                if (c.IsOutput) { output ??= c; }
                else { input ??= c; }
            }
            return (input, output);
        }

        /// <summary>What had no grid, into the system that carries the station.</summary>
        private static void Merge(PowerSystem into, PowerSystem lost)
        {
            into.Facts.Dry += lost.Facts.Dry;
            into.Facts.Down += lost.Facts.Down;
            into.Facts.Loose += lost.Facts.Loose;
            into.Facts.DryCount += lost.Facts.DryCount;
            into.Facts.DownCount += lost.Facts.DownCount;
            into.Facts.LooseCount += lost.Facts.LooseCount;
            into.Facts.LooseDevices += lost.Facts.LooseDevices;
            into.Dry.AddRange(lost.Dry);
            into.Down.AddRange(lost.Down);
            into.Loose.AddRange(lost.Loose);
        }

        /// <summary>The group of a grid (made on first sight).</summary>
        private static Group GroupOf(GridInfo grid)
        {
            if (!groups.TryGetValue(grid, out var g))
            {
                groups[grid] = g = new Group();
                g.Wire = g.System = g;
            }
            return g;
        }

        /// <summary>The group's root in the relay join.</summary>
        private static Group Root(Group g)
        {
            while (g.Wire != g) { g = g.Wire = g.Wire.Wire; }
            return g;
        }

        /// <summary>The group's root in the system join.</summary>
        private static Group SystemRoot(Group g)
        {
            while (g.System != g) { g = g.System = g.System.System; }
            return g;
        }

        /// <summary>The system a group belongs to (made on first sight).</summary>
        private static PowerSystem SystemOf(Group g)
        {
            var root = SystemRoot(g);
            if (!systems.TryGetValue(root, out var s)) { systems[root] = s = new PowerSystem(); }
            return s;
        }
    }
}
