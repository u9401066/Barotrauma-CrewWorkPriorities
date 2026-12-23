using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Power: what the grid delivers, and the devices on the way from the reactor.</summary>
    internal static partial class DamageControl
    {
        /// <summary>The parts of the power scan (<see cref="Part"/>), by their buckets.</summary>
        private static readonly int PowerParts = ItemScan.MaskOf(ScanBucket.Reactor, ScanBucket.PowerTransfer, ScanBucket.PowerContainer, ScanBucket.Pump, ScanBucket.OxygenGenerator);
        /// <summary>Where fuel rods can be found (<see cref="FuelTag"/>; made on first use), and the scratch list of that look (emptied after it).</summary>
        private static ItemScan.PrefabFilter fuelRods;
        private static readonly List<Item> rodScratch = new List<Item>();

        /// <summary>Our power parts as they are now, and whether there is a usable rod aboard outside a reactor.</summary>
        private static void ScanPower()
        {
            ReactorBroken = ReactorOnline = hasReactor = fuelAboard = false;
            ShipFacts.Reactors.Clear();
            batteries.Clear();
            loads.Clear();
            bridges.Clear();
            brokenLinks.Clear();
            float charge = 0f, capacity = 0f;
            foreach (var item in Item.ItemList)
            {
                // 2.26.0: the parts first (few items are one), then whose it is.
                if (item.Removed || !ItemScan.Is(item, PowerParts) || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                var info = Describe(item);
                switch (info.Part)
                {
                    case Part.Reactor:
                        var reactor = item.GetComponent<Reactor>();
                        hasReactor = true;
                        ShipFacts.Reactors.Add(reactor);
                        if (item.Condition <= 0f) { ReactorBroken |= Awareness.Known(Awareness.Kind.Device, item); }
                        else if (ShipFacts.IsProducing(reactor)) { ReactorOnline = true; }
                        continue;
                    case Part.Link:
                        if (item.Condition <= 0f)
                        {
                            brokenLinks.Add(item);
                            continue;
                        }
                        bridges.Add(item);
                        if (info.Battery && item.GetComponent<PowerContainer>() is PowerContainer battery)
                        {
                            charge += battery.Charge;
                            capacity += battery.GetCapacity();
                            if (battery.Charge > 0f) { batteries.Add(item); }
                        }
                        continue;
                    case Part.Pump:
                    case Part.Oxygen:
                        loads.Add(item);
                        continue;
                }
            }
            fuelRods ??= new ItemScan.PrefabFilter(p => p.Tags.Contains(FuelTag), noBanned: false, new[] { FuelTag });
            ItemScan.CandidatesNow(fuelRods, rodScratch);
            foreach (var rod in rodScratch)
            {
                if (rod.Condition > 0f && rod.HasTag(FuelTag) && WorldState.IsCrewSub(rod.Submarine) && !WorldState.IsDecor(rod) && Describe(rod).Part == Part.Other &&
                    rod.Container?.GetComponent<Reactor>() == null)
                {
                    fuelAboard = true;
                    break;
                }
            }
            rodScratch.Clear();
            Battery = capacity > 0f ? charge / capacity : -1f;
            batteryCharge = charge;
            ScanSupplyPaths();
        }

        private static DeviceInfo Describe(Item item)
        {
            if (devices.TryGetValue(item.Prefab, out var info)) { return info; }
            bool container = item.GetComponent<PowerContainer>() != null;
            bool fixedItem = item.GetComponent<Pickable>() == null;
            info = new DeviceInfo
            {
                Part = item.GetComponent<Reactor>() != null ? Part.Reactor
                    : (container && fixedItem) || item.GetComponent<PowerTransfer>() != null ? Part.Link
                    : item.GetComponent<Pump>() != null ? Part.Pump
                    : item.GetComponent<OxygenGenerator>() != null ? Part.Oxygen
                    : Part.Other,
                Critical = container || item.Prefab.Tags.Any(t => ItemRepairPriority.Prefabs.TryGet(t, out var weight) && weight.Priority >= CriticalTagWeight),
                Battery = container && fixedItem,
            };
            devices[item.Prefab] = info;
            return info;
        }

        // ---------------------------------------------------------------- supply paths

        /// <summary>
        /// Option C: of the dead junction boxes/batteries, the ones whose repair would bring power back from the reactor
        /// (or, without one, a charged battery) to a pump or oxygen generator that is cut off. The game's power grids are
        /// the wired components each item conducts within; working junction boxes, relays and batteries join theirs.
        /// A dead one isolates its own wires, so it sits between grids: on the path when one side reaches a power
        /// source and another reaches a cut-off pump/oxygen generator (possibly through other dead ones).
        /// Only runs while something is dead, and only when that set changes (or every few seconds for rewiring).
        /// </summary>
        private static void ScanSupplyPaths()
        {
            if (brokenLinks.Count == 0)
            {
                supplyPath.Clear();
                pathSignature = 0;
                return;
            }
            int signature = 17;
            foreach (var item in brokenLinks) { signature = unchecked(signature * 31 + item.ID); }
            double now = GameClock.Now;
            if (signature == pathSignature && now < nextPathScan) { return; }
            pathSignature = signature;
            nextPathScan = now + PathRescan;

            var previous = new HashSet<Item>(supplyPath);
            supplyPath.Clear();
            gridParent.Clear();
            foreach (var bridge in bridges)
            {
                var connections = bridge.Connections;
                if (connections == null) { continue; }
                object first = null;
                foreach (var c in connections)
                {
                    if (!c.IsPower) { continue; }
                    if (first == null) { first = GridKey(c); }
                    else { Join(first, GridKey(c)); }
                }
            }
            var broken = new HashSet<Item>(brokenLinks);
            var live = new HashSet<object>();
            if (hasReactor)
            {
                foreach (var reactor in ShipFacts.Reactors) { AddSides(reactor.Item, broken, live); }
            }
            else
            {
                foreach (var battery in batteries) { AddSides(battery, broken, live); }
            }
            var dark = new HashSet<object>();
            var sides = new HashSet<object>();
            int cutOff = 0;
            foreach (var load in loads)
            {
                sides.Clear();
                AddSides(load, broken, sides);
                if (sides.Count == 0 || sides.Overlaps(live)) { continue; }
                dark.UnionWith(sides);
                cutOff++;
            }
            if (live.Count > 0 && dark.Count > 0)
            {
                // Dead links and the grids they touch.
                var wiring = new Dictionary<object, List<object>>();
                foreach (var item in brokenLinks)
                {
                    var connections = item.Connections;
                    if (connections == null) { continue; }
                    foreach (var c in connections)
                    {
                        if (!c.IsPower) { continue; }
                        foreach (var r in c.Recipients)
                        {
                            if (r?.Item == null || r.Item == item || !r.IsPower) { continue; }
                            Wire(wiring, item, broken.Contains(r.Item) ? r.Item : Root(GridKey(r)));
                        }
                    }
                }
                foreach (var item in brokenLinks)
                {
                    if (!wiring.TryGetValue(item, out var neighbours) || neighbours.Count < 2) { continue; }
                    var toLive = new List<object>();
                    var toDark = new List<object>();
                    foreach (var n in neighbours)
                    {
                        Reach(wiring, n, item, live, dark, out bool reachesLive, out bool reachesDark);
                        if (reachesLive) { toLive.Add(n); }
                        if (reachesDark) { toDark.Add(n); }
                    }
                    // Two distinct sides needed: one fed, one cut off (a box hanging off one side alone feeds nothing new).
                    if (toLive.Count > 0 && toDark.Count > 0 && !(toLive.Count == 1 && toDark.Count == 1 && toLive[0] == toDark[0]))
                    {
                        supplyPath.Add(item);
                    }
                }
            }
            if (supplyPath.Count > 0 && !supplyPath.SetEquals(previous) && Config.IsAuthority &&
                supplyPath.Where(i => Awareness.Known(Awareness.Kind.Device, i)).ToList() is { Count: > 0 } known)
            {
                Log.Line($"[CWP] 供電中斷：{string.Join("、", known.Select(i => i.Name))} 損毀，" +
                    $"{cutOff} 台泵浦/製氧機斷電 → 這些電箱優先修（其他損毀電箱排在後面）", Color.Orange);
                Speech.Say(Speech.Anyone(c => Speech.IsJob(c, "engineer")), Talk.Alert, Topic.Damage,
                    $"{string.Join("、", known.Select(i => i.Name).Distinct())} 壞了，{cutOff} 台泵浦/製氧機沒電，先修這些電箱！", "cwppower", 60f, crew: true);
            }
        }

        private static object GridKey(Connection c) => (object)c.Grid ?? c;

        private static object Root(object key)
        {
            if (!gridParent.TryGetValue(key, out var parent) || parent == key) { return key; }
            var root = Root(parent);
            gridParent[key] = root;
            return root;
        }

        private static void Join(object a, object b)
        {
            a = Root(a);
            b = Root(b);
            if (a != b) { gridParent[a] = b; }
        }

        /// <summary>The grids an item draws from or feeds: its own, plus those wired to it unless through a dead link.</summary>
        private static void AddSides(Item item, HashSet<Item> broken, HashSet<object> sides)
        {
            var connections = item.Connections;
            if (connections == null) { return; }
            foreach (var c in connections)
            {
                if (!c.IsPower) { continue; }
                sides.Add(Root(GridKey(c)));
                foreach (var r in c.Recipients)
                {
                    if (r?.Item != null && r.IsPower && !broken.Contains(r.Item)) { sides.Add(Root(GridKey(r))); }
                }
            }
        }

        private static void Wire(Dictionary<object, List<object>> wiring, object a, object b)
        {
            if (!wiring.TryGetValue(a, out var fromA)) { wiring[a] = fromA = new List<object>(); }
            if (!fromA.Contains(b)) { fromA.Add(b); }
            if (!wiring.TryGetValue(b, out var fromB)) { wiring[b] = fromB = new List<object>(); }
            if (!fromB.Contains(a)) { fromB.Add(a); }
        }

        private static void Reach(Dictionary<object, List<object>> wiring, object start, Item without, HashSet<object> live, HashSet<object> dark,
            out bool reachesLive, out bool reachesDark)
        {
            reachesLive = reachesDark = false;
            var seen = new HashSet<object> { without, start };
            var queue = new Queue<object>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                if (live.Contains(node)) { reachesLive = true; }
                if (dark.Contains(node)) { reachesDark = true; }
                if (reachesLive && reachesDark) { return; }
                if (!wiring.TryGetValue(node, out var next)) { continue; }
                foreach (var n in next)
                {
                    if (seen.Add(n)) { queue.Enqueue(n); }
                }
            }
        }

        /// <summary>A dead junction box/battery between the reactor and a pump or oxygen generator that lost power.</summary>
        public static bool OnSupplyPath(Item item) => item != null && supplyPath.Contains(item);
    }
}
