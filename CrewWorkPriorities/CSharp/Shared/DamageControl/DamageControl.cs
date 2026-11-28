using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control after a disaster (reactor destroyed, hull breached, flooding): revive the downed first,
    /// seal a dry base, restore power and life support, then reclaim the sub room by room outward from the base.
    /// </summary>
    internal static class DamageControl
    {
        /// <summary>&lt;Crisis&gt;: when damage control escalates to a crisis.</summary>
        internal static class Settings
        {
            /// <summary>Crisis: the base fills up within this many seconds at the current inflow.</summary>
            public static float FloodEta = 60f;
            /// <summary>Crisis: this many breaches (or more) per bot that can weld.</summary>
            public static float BreachesPerHand = 3f;

            public static void Load(SectionReader r)
            {
                FloodEta = Math.Max(0f, r.Float("floodeta", 60f));
                BreachesPerHand = Math.Max(1f, r.Float("breachesperhand", 3f));
            }
        }

        public enum ReactorNeed { None, NoPower, Overheat }

        private const double HoldTime = 30.0;
        private const int BreachThreshold = 3;
        private const int RoomThreshold = 2;
        private const float FloodedWater = 50f;
        private const float DryWater = 30f;
        private const float LowOxygen = 30f;
        /// <summary>Below this share of battery charge the reactor becomes the bottleneck again.</summary>
        private const float BatteryReserve = 0.25f;
        /// <summary>Seconds under way (undocked) before an untouched, unpowered reactor gets started.</summary>
        private const double UnderwayDelay = 20.0;
        private const float RingFalloff = 0.6f;
        private const float MinWeight = 0.15f;
        private const float MinorWeight = 0.3f;
        private const float CriticalFloor = 0.55f;
        private const float CriticalTagWeight = 2f;
        /// <summary>Share of a critical device's weight that comes from its place in the power chain (the rest from its ring).</summary>
        private const float ChainShare = 0.6f;
        /// <summary>Electronics under water corrode again right after a repair: they wait for the pumps.</summary>
        private const float SubmergedFactor = 0.4f;
        private const float MinPowerCharge = 0.05f;
        /// <summary>Water pooling in a breached room: the leak is real, time to suit up.</summary>
        private const float LeakWater = 5f;
        /// <summary>While breaches still let water in, only a critical device that lost this much of its function outranks the leaks.</summary>
        private const float FailingLoss = 0.75f;
        /// <summary>Share of a critical device's weight that comes from the function it lost (the rest from chain and ring).</summary>
        private const float LossShare = 0.5f;
        /// <summary>A dead junction box/battery that isn't between the reactor and a pump or oxygen generator.</summary>
        private const float OffPathLoss = 0.5f;
        /// <summary>Triage: a device this far back up works again; the next one that is out comes first, the rest later.</summary>
        public const float TriageCondition = 30f;
        private const double ClaimTime = 30.0;
        private const double DeferTime = 90.0;
        private const double PathRescan = 10.0;

        private static readonly FieldInfo OptimalTemperature = AccessTools.Field(typeof(Reactor), "optimalTemperature");
        private static readonly MethodInfo LastUserSetter = AccessTools.PropertySetter(typeof(Reactor), nameof(Reactor.LastUser));
        // The LastUser setter returns early when the user is already null, leaving the player flag set.
        private static readonly MethodInfo WasPlayerSetter = AccessTools.PropertySetter(typeof(Reactor), nameof(Reactor.LastUserWasPlayer));
        private static readonly Identifier FuelTag = "reactorfuel".ToIdentifier();
        private const float RefuelSkill = 0.3f;

        private static double lastTrigger = double.NegativeInfinity;
        private static double lastFlood = double.NegativeInfinity;
        private static readonly Dictionary<Hull, int> rings = new Dictionary<Hull, int>();
        private static readonly HashSet<Item> emergency = new HashSet<Item>();
        private static readonly List<Reactor> reactors = new List<Reactor>();
        public static IReadOnlyList<Reactor> Reactors => reactors;
        private static readonly Dictionary<Item, ReactorNeed> reactorNeeds = new Dictionary<Item, ReactorNeed>();
        private static readonly Dictionary<Item, Character> reactorHands = new Dictionary<Item, Character>();
        private static readonly Dictionary<ItemPrefab, bool> waterDecay = new Dictionary<ItemPrefab, bool>();
        private static bool fuelAboard;

        private enum Part { Other, Reactor, Link, Pump, Oxygen }

        /// <summary>What a device is, looked up once per prefab (priority checks run every frame for every bot).</summary>
        private sealed class DeviceInfo
        {
            public Part Part;
            public bool Critical;
            /// <summary>Fixed battery/supercapacitor (a battery cell in a toolbox doesn't power the sub).</summary>
            public bool Battery;
        }
        private static readonly Dictionary<ItemPrefab, DeviceInfo> devices = new Dictionary<ItemPrefab, DeviceInfo>();

        // Power grid of the crew sub, collected by ScanPower for the supply-path analysis.
        private static readonly List<Item> batteries = new List<Item>();
        private static readonly List<Item> loads = new List<Item>();
        private static readonly List<Item> bridges = new List<Item>();
        private static readonly List<Item> brokenLinks = new List<Item>();
        private static readonly HashSet<Item> supplyPath = new HashSet<Item>();
        private static readonly Dictionary<object, object> gridParent = new Dictionary<object, object>();
        private static int pathSignature;
        private static double nextPathScan;

        // Triage: critical devices that are out, which bot is on its way to each, and what it left half done for them.
        private static readonly List<Item> outages = new List<Item>();
        private static readonly Dictionary<Item, (Character Bot, double Time)> claims = new Dictionary<Item, (Character, double)>();
        private static readonly Dictionary<(Character Bot, Item Item), double> deferred = new Dictionary<(Character, Item), double>();

        public static bool Active { get; private set; }
        public static bool ReactorBroken { get; private set; }
        public static int Breaches { get; private set; }
        public static int FloodedRooms { get; private set; }
        public static int StaleRooms { get; private set; }
        public static bool ReactorOnline { get; private set; }
        private static bool hasReactor;
        /// <summary>Charge of the working fixed batteries / supercapacitors, 0-1 (-1 = none).</summary>
        public static float Battery { get; private set; } = -1f;
        /// <summary>No reactor power and too little battery left: restarting the reactor comes first.</summary>
        public static bool ReactorUrgent => hasReactor && !ReactorOnline && Battery < BatteryReserve;
        /// <summary>Pumps and oxygen generators can run (reactor power or some battery charge left).</summary>
        public static bool HasPower => ReactorOnline || Battery > MinPowerCharge;
        /// <summary>No open hull breach lets water into the base.</summary>
        public static bool BaseSealed { get; private set; } = true;
        /// <summary>
        /// Water is getting in: a breach with water pooling behind it, or (damage control) several rooms flooded or no
        /// dry room left. Everyone gets into a diving suit and keeps it on; with a suit a flooded room is safe to work
        /// in instead of a place to flee. Waiting for rooms to fill first left the lockers under water and the bots
        /// without a suit when the pressure turned lethal.
        /// </summary>
        public static bool Flooding { get; private set; }
        /// <summary>Everyone into a diving suit: water coming in, or a boss closing in (suited before it rams the hull, not mid-fight).</summary>
        public static bool SuitUp => Flooding || Gunnery.BossActive;
        /// <summary>Why everyone is suiting up, for the logs and lines.</summary>
        public static string SuitReason => Flooding ? "船艙進水" : "大型怪物接近";
        /// <summary>0 = peace, 1 = damage control, 2 = crisis (precious tools and foam grenades allowed).</summary>
        public static int Level { get; private set; }
        public static string CrisisReason { get; private set; } = "";
        public static double CrisisEnded { get; private set; } = double.NegativeInfinity;
        private static double lastCrisis = double.NegativeInfinity;
        /// <summary>Water volume, time and smoothed net inflow (volume/s) per room, while damage control is on.</summary>
        private static readonly Dictionary<Hull, (float Water, double Time, float Rate)> inflow = new Dictionary<Hull, (float, double, float)>();
        public static IReadOnlyCollection<Item> EmergencyItems => emergency;
        public static IEnumerable<Hull> BaseHulls => rings.Where(p => p.Value == 0).Select(p => p.Key);
        public static IEnumerable<Hull> NextHulls => rings.Where(p => p.Value == 1).Select(p => p.Key);

        public static void Reset()
        {
            lastTrigger = double.NegativeInfinity;
            lastFlood = double.NegativeInfinity;
            lastCrisis = double.NegativeInfinity;
            CrisisEnded = double.NegativeInfinity;
            Level = 0;
            CrisisReason = "";
            inflow.Clear();
            Active = false;
            Flooding = false;
            BaseSealed = true;
            DoorControl.Reset();
            Precious.Reset();
            FoamGrenades.Reset();
            rings.Clear();
            emergency.Clear();
            reactors.Clear();
            reactorNeeds.Clear();
            reactorHands.Clear();
            devices.Clear();
            batteries.Clear();
            loads.Clear();
            bridges.Clear();
            brokenLinks.Clear();
            supplyPath.Clear();
            gridParent.Clear();
            pathSignature = 0;
            nextPathScan = 0.0;
            outages.Clear();
            claims.Clear();
            deferred.Clear();
        }

        public static void Refresh()
        {
            var hulls = Hull.HullList.Where(h => !h.IsWetRoom && WorldState.IsCrewSub(h.Submarine)).ToList();
            // Only what the crew knows: breaches someone noticed, room levels as last seen.
            var breaches = Gap.GapList.Where(g => IsBreach(g) && Awareness.Known(Awareness.Kind.Breach, g)).ToList();
            ScanPower();
            Breaches = breaches.Count;
            FloodedRooms = hulls.Count(h => Awareness.Water(h) > FloodedWater);
            StaleRooms = hulls.Count(h => Awareness.Oxygen(h) < LowOxygen);

            double now = Timing.TotalTime;
            // Single rooms (an airlock after docking, a tiny unventilated hull) aren't a disaster.
            if (ReactorBroken || Breaches >= BreachThreshold || FloodedRooms >= RoomThreshold || StaleRooms >= RoomThreshold)
            {
                lastTrigger = now;
            }
            Active = now - lastTrigger < HoldTime;
            ScanReactors();

            rings.Clear();
            emergency.Clear();
            outages.Clear();
            BaseSealed = true;
            bool wet = false;
            bool dryBase = true;
            if (Active)
            {
                dryBase = MapRings(hulls);
                BaseSealed = !breaches.Any(g => g.linkedTo.Any(e => e is Hull h && Ring(h) == 0));
                FindEmergencies();
                wet = hulls.Count > 0 && (!dryBase || FloodedRooms >= RoomThreshold || (Breaches > 0 && FloodedRooms > 0));
            }
            if (outages.Count == 0)
            {
                claims.Clear();
                deferred.Clear();
            }
            bool leaking = breaches.Any(g => g.linkedTo.Any(e => e is Hull h && !h.IsWetRoom && Awareness.Water(h) >= LeakWater));
            if (wet || leaking) { lastFlood = now; }
            bool wasFlooding = Flooding;
            Flooding = now - lastFlood < HoldTime;
            if (wasFlooding && !Flooding) { Speech.Forget("cwpflood"); }
            if (Flooding && !wasFlooding && Config.IsAuthority)
            {
                DebugConsole.NewMessage($"[CWP] 進水（破洞 {Breaches}、淹水過半 {FloodedRooms}/{hulls.Count} 間）→ 全員先穿潛水衣，下水照常搶修", Color.Orange);
                Speech.Say(Speech.Anyone(), Talk.Alert, Topic.Damage,
                    $"船艙進水了（破洞 {Breaches} 個、{FloodedRooms} 間淹水過半）！大家先穿潛水衣，下水照常搶修。", "cwpflood", 120f, crew: true);
            }
            UpdateCrisis(hulls, dryBase, now);
            DoorControl.Update();
            BuddyAid.Update();
            OutsideRescue.Update();
            Precious.Update();
            FoamGrenades.Update(breaches);
        }

        /// <summary>
        /// Crisis (level 2): the welders alone won't hold. The base fills up within a minute at the current inflow (or no
        /// dry room is left while water still comes in), the breaches far outnumber the bots that can weld, or the base
        /// runs out of air with no power for the oxygen generators. Held for 30 s after the last trigger.
        /// </summary>
        private static void UpdateCrisis(List<Hull> hulls, bool dryBase, double now)
        {
            string reason = null;
            if (Active)
            {
                TrackInflow(hulls, now);
                var reasons = new List<string>();
                if (!dryBase && Breaches > 0)
                {
                    reasons.Add("已沒有乾燥房間、破洞仍在進水");
                }
                else if (!BaseSealed && Settings.FloodEta > 0f)
                {
                    float room = 0f, rate = 0f;
                    foreach (var pair in rings)
                    {
                        if (pair.Value != 0) { continue; }
                        room += Math.Max(0f, pair.Key.Volume - Awareness.WaterVolume(pair.Key));
                        if (inflow.TryGetValue(pair.Key, out var state)) { rate += state.Rate; }
                    }
                    if (rate > 0f && room / rate < Settings.FloodEta) { reasons.Add($"基地約 {room / rate:0} 秒後淹滿"); }
                }
                if (Breaches >= BreachThreshold)
                {
                    int hands = LeakHands();
                    if (Breaches >= Math.Max(BreachThreshold, Settings.BreachesPerHand * hands)) { reasons.Add($"破洞 {Breaches}／能焊的人 {hands}"); }
                }
                if (!HasPower && StaleRooms >= Math.Max(RoomThreshold, (hulls.Count + 1) / 2))
                {
                    reasons.Add($"缺氧 {StaleRooms}/{hulls.Count} 間且沒有電力");
                }
                if (reasons.Count > 0)
                {
                    lastCrisis = now;
                    reason = string.Join("、", reasons);
                }
            }
            else
            {
                inflow.Clear();
                lastCrisis = double.NegativeInfinity;
            }
            int level = !Active ? 0 : now - lastCrisis < HoldTime ? 2 : 1;
            if (reason != null) { CrisisReason = reason; }
            if (level == Level) { return; }
            if (Level == 2) { CrisisEnded = now; }
            if (Config.IsAuthority)
            {
                if (level == 2)
                {
                    string allowed = Precious.Settings.Items.Length > 0 ? $"允許珍貴工具（{string.Join(",", Precious.Settings.Items)}）" : "未設定珍貴工具";
                    DebugConsole.NewMessage($"[CWP] 危急：{CrisisReason} → {allowed}{(FoamGrenades.Settings.Enabled ? "、泡沫手榴彈" : "")}", Color.Red);
                    Speech.Forget("cwpcrisisend");
                    string tools = Precious.Settings.Items.Length > 0 ? "珍貴工具可以拿出來用了" : "能用的都拿出來";
                    Speech.Say(Speech.Anyone(), Talk.Alert, Topic.Damage, $"情況危急：{CrisisReason}！全力搶修，{tools}。", "cwpcrisis", 120f, crew: true);
                }
                else if (Level == 2)
                {
                    DebugConsole.NewMessage($"[CWP] 危急解除 → 珍貴工具停用，{Precious.ReturnDelay:0} 秒後歸位", Color.LightGreen);
                    Speech.Forget("cwpcrisis");
                    Speech.Say(Speech.Anyone(), Talk.Report, Topic.Damage, Precious.Settings.Items.Length > 0 ? "危急解除了，珍貴工具等一下收回原處。" : "危急解除了。",
                        "cwpcrisisend", 120f, crew: true);
                }
            }
            Level = level;
            if (level < 2) { CrisisReason = ""; }
        }

        private static void TrackInflow(List<Hull> hulls, double now)
        {
            foreach (var hull in hulls)
            {
                float water = Awareness.WaterVolume(hull);
                float rate = 0f;
                if (inflow.TryGetValue(hull, out var state) && now > state.Time)
                {
                    float measured = (water - state.Water) / (float)(now - state.Time);
                    rate = 0.5f * state.Rate + 0.5f * measured;
                }
                inflow[hull] = (water, now, rate);
            }
        }

        /// <summary>Available bots that seal leaks (their own task or an order).</summary>
        private static int LeakHands()
        {
            int hands = 0;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                if (manager.HasOrder<AIObjectiveFixLeaks>()) { hands++; continue; }
                var fix = manager.GetObjective<AIObjectiveFixLeaks>();
                if (fix == null) { continue; }
                var profile = Config.IsManagedBot(c) ? Config.GetProfile(c) : null;
                if (profile != null && Config.DisableUnlisted && profile.Find(fix, out _) == null) { continue; }
                hands++;
            }
            return hands;
        }

        public static bool IsBreach(Gap gap) => IsLeak(gap) && !gap.IsRoomToRoom;

        /// <summary>A hole in a wall a welder can fix (vanilla FixLeaks rules): wall sections linked to no room never count.</summary>
        public static bool IsLeak(Gap gap) =>
            gap.ConnectedWall != null && gap.ConnectedDoor == null && gap.Open > 0f && gap.ConnectedWall.MaxHealth > 0f &&
            gap.linkedTo.Any(l => l != null) && WorldState.IsCrewSub(gap.Submarine);

        private static void ScanPower()
        {
            ReactorBroken = ReactorOnline = hasReactor = fuelAboard = false;
            reactors.Clear();
            batteries.Clear();
            loads.Clear();
            bridges.Clear();
            brokenLinks.Clear();
            float charge = 0f, capacity = 0f;
            foreach (var item in Item.ItemList)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                var info = Describe(item);
                switch (info.Part)
                {
                    case Part.Reactor:
                        var reactor = item.GetComponent<Reactor>();
                        hasReactor = true;
                        reactors.Add(reactor);
                        if (item.Condition <= 0f) { ReactorBroken |= Awareness.Known(Awareness.Kind.Device, item); }
                        else if (IsProducing(reactor)) { ReactorOnline = true; }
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
                if (item.Condition > 0f && item.HasTag(FuelTag) && item.Container?.GetComponent<Reactor>() == null)
                {
                    fuelAboard = true;
                }
            }
            Battery = capacity > 0f ? charge / capacity : -1f;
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
            double now = Timing.TotalTime;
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
                foreach (var reactor in reactors) { AddSides(reactor.Item, broken, live); }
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
                DebugConsole.NewMessage($"[CWP] 供電中斷：{string.Join("、", known.Select(i => i.Name))} 損毀，" +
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

        // ---------------------------------------------------------------- reactor

        /// <summary>Actually feeding the grid: on, fuelled, fission and turbine both up.</summary>
        public static bool IsProducing(Reactor reactor) =>
            reactor.PowerOn && reactor.AvailableFuel > 0f && reactor.FissionRate > 1f && reactor.TurbineOutput > 1f;

        /// <summary>Above the optimal range a fire starts within seconds; above the allowed range the meltdown timer runs.</summary>
        public static bool IsOverheating(Reactor reactor) =>
            reactor.PowerOn && (reactor.TemperatureCritical || (OptimalTemperature?.GetValue(reactor) is Vector2 optimal && reactor.Temperature > optimal.Y));

        public static ReactorNeed Need(Item reactor) => reactor != null && reactorNeeds.TryGetValue(reactor, out var need) ? need : ReactorNeed.None;

        /// <summary>Some reactor is overheating or not producing while power is needed.</summary>
        public static bool AnyReactorNeed => reactorNeeds.Values.Any(n => n != ReactorNeed.None);

        /// <summary>The one bot that should run this reactor right now (null = anyone / nobody needed).</summary>
        public static Character ReactorHand(Item reactor) => reactor != null && reactorHands.TryGetValue(reactor, out var hand) ? hand : null;

        /// <summary>The bot is the one running an overheating reactor.</summary>
        public static bool IsOverheatHand(Character character) => reactorHands.Any(p => p.Value == character && Need(p.Key) == ReactorNeed.Overheat);

        /// <summary>The bot is the one assigned to some reactor.</summary>
        public static bool IsReactorHand(Character character) => character != null && reactorHands.ContainsValue(character);

        private static ReactorNeed Evaluate(Reactor reactor)
        {
            // A broken reactor is a repair job first.
            if (reactor.Item.Condition <= 0f) { return ReactorNeed.None; }
            // Under automatic control the reactor cools itself (and a bot wouldn't touch it anyway).
            if (IsOverheating(reactor)) { return reactor.AutoTemp ? ReactorNeed.None : ReactorNeed.Overheat; }
            if (IsProducing(reactor)) { return ReactorNeed.None; }
            // Another reactor already feeds the grid: leave the spare alone.
            if (ReactorOnline) { return ReactorNeed.None; }
            // Spent and no fuel rod aboard: nothing a bot could do there.
            if (reactor.AvailableFuel <= 0f && !fuelAboard) { return ReactorNeed.None; }
            // Under way on batteries with nobody having touched the reactor (not a deliberate shutdown by the player).
            bool underway = WorldState.UndockedFor >= UnderwayDelay && !reactor.LastUserWasPlayer;
            bool powerNeeded = Active || (Battery >= 0f && Battery < BatteryReserve) || underway;
            return powerNeeded ? ReactorNeed.NoPower : ReactorNeed.None;
        }

        /// <summary>
        /// Picks one bot per reactor in trouble (overheating, or not producing while the sub needs power), and
        /// releases the player's claim on it: vanilla bots never touch a reactor the player used last, even when
        /// the player has walked away and it's melting down.
        /// </summary>
        private static void ScanReactors()
        {
            reactorNeeds.Clear();
            foreach (var reactor in reactors)
            {
                var item = reactor.Item;
                var need = Evaluate(reactor);
                // Overheating shows on the reactor panel (and sets off the siren when critical); nobody looking, nobody knows.
                if (need == ReactorNeed.Overheat && !Awareness.Known(Awareness.Kind.Overheat, item)) { need = ReactorNeed.None; }
                reactorNeeds[item] = need;
                reactorHands.TryGetValue(item, out var previous);
                reactorHands.Remove(item);
                if (need == ReactorNeed.None || !Config.IsAuthority) { continue; }
                // The player is at the controls.
                if (Character.CharacterList.Any(c => c.IsPlayer && !c.IsDead && c.SelectedItem == item)) { continue; }
                var hand = PickHand(item, reactor, previous);
                if (hand == null) { continue; }
                reactorHands[item] = hand;
                if (reactor.LastUserWasPlayer && LastUserSetter != null)
                {
                    LastUserSetter.Invoke(reactor, new object[] { null });
                    if (reactor.LastUserWasPlayer) { WasPlayerSetter?.Invoke(reactor, new object[] { false }); }
                    string why = need == ReactorNeed.Overheat ? $"過熱（溫度 {reactor.Temperature:0}）" : "沒有供電";
                    DebugConsole.NewMessage($"[CWP] {item.Name}{why}，玩家不在控制台 → 交給 {hand.Name} 接手", Color.Orange);
                    Speech.Say(hand, Talk.Report, Topic.Damage, $"{item.Name}{why}，我來接手！", $"cwpreactor{item.ID}", 60f, fresh: true);
                }
            }
        }

        private static Character PickHand(Item item, Reactor reactor, Character previous)
        {
            Character best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                // Someone ordered to run it is the hand.
                if (manager.CurrentOrders.Any(o => o.Objective is AIObjectiveOperateItem op && op.Component == reactor)) { return c; }
                if (!Config.IsManagedBot(c) || Config.GetProfile(c) == null) { continue; }
                var operate = manager.Objectives.OfType<AIObjectiveOperateItem>().FirstOrDefault(o => o.Component == reactor);
                if (operate == null) { continue; }
                if (item.CurrentHull != null && ai.UnsafeHulls.Contains(item.CurrentHull)) { continue; }
                // Vanilla bots below this skill never load fuel rods.
                if (reactor.AvailableFuel <= 0f && reactor.DegreeOfSuccess(c) <= RefuelSkill) { continue; }
                // Skill first; whoever is already at the controls stays; bots tied up by emergencies or orders come last.
                float score = reactor.DegreeOfSuccess(c);
                if (manager.CurrentObjective == operate) { score += 10f; }
                else if (manager.CurrentObjective != null && manager.CurrentObjective.Priority >= AIObjectiveManager.LowestOrderPriority) { score -= 5f; }
                if (c == previous) { score += 0.25f; }
                score -= Vector2.Distance(c.WorldPosition, item.WorldPosition) / 20000f;
                if (score > bestScore)
                {
                    best = c;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// The base is every livable room (dry, breathable, no fire); if none is left, the least flooded ones.
        /// Every other room gets its distance in rooms from the base. Returns false when no dry room is left.
        /// </summary>
        private static bool MapRings(List<Hull> hulls)
        {
            if (hulls.Count == 0) { return true; }
            var members = new HashSet<Hull>(hulls);
            var seeds = hulls.Where(h => Awareness.Water(h) < DryWater && Awareness.Oxygen(h) >= LowOxygen && !Awareness.Known(Awareness.Kind.Fire, h)).ToList();
            bool dry = seeds.Count > 0;
            if (!dry)
            {
                float least = hulls.Min(h => Awareness.Water(h));
                seeds = hulls.Where(h => Awareness.Water(h) <= least + 10f).ToList();
            }
            var queue = new Queue<Hull>();
            foreach (var hull in seeds)
            {
                rings[hull] = 0;
                queue.Enqueue(hull);
            }
            while (queue.Count > 0)
            {
                var hull = queue.Dequeue();
                int next = rings[hull] + 1;
                foreach (var gap in hull.ConnectedGaps)
                {
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is Hull other && members.Contains(other) && !rings.ContainsKey(other))
                        {
                            rings[other] = next;
                            queue.Enqueue(other);
                        }
                    }
                }
            }
            return dry;
        }

        /// <summary>Critical devices that no available bot is skilled enough to repair on its own.</summary>
        private static void FindEmergencies()
        {
            var crew = new List<(Character Bot, AIObjectiveRepairItems Repair)>();
            foreach (var c in Character.CharacterList)
            {
                if (!c.IsBot || !WorldState.IsAvailable(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var repair = manager.CurrentOrder as AIObjectiveRepairItems ?? manager.GetObjective<AIObjectiveRepairItems>();
                if (repair != null) { crew.Add((c, repair)); }
            }
            foreach (var item in Item.RepairableItems)
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || !IsCritical(item)) { continue; }
                if (!item.Repairables.Any(r => r.IsBelowRepairThreshold) || !Awareness.Known(Awareness.Kind.Device, item)) { continue; }
                if (item.Condition <= 0f && Loss(item) >= FailingLoss && !WaitsForPumps(item)) { outages.Add(item); }
                if (crew.Any(f => Covers(f.Repair, item) && Success(f.Bot, item) >= AIObjectiveRepairItems.RequiredSuccessFactor)) { continue; }
                emergency.Add(item);
            }
        }

        public static bool IsEmergency(Item item) => item != null && emergency.Contains(item);

        /// <summary>Power, propulsion, navigation and life support (the job file's repair weights ≥ 2, plus batteries).</summary>
        public static bool IsCritical(Item item) => Describe(item).Critical;

        public static bool IsReactor(Item item) => Describe(item).Part == Part.Reactor;

        /// <summary>
        /// Option A: share of the device's function lost at its current condition (0 = works fully, 1 = out), not just
        /// its damage. Oxygen output falls with condition squared, pump flow only halves, engine force follows condition;
        /// junction boxes and batteries conduct until they break, and the reactor's output doesn't depend on condition
        /// (a worn one is only a risk). A dead junction box/battery off the reactor → pump/oxygen path counts half.
        /// </summary>
        public static float Loss(Item item)
        {
            var info = Describe(item);
            if (item.Condition <= 0f) { return info.Part == Part.Link && !supplyPath.Contains(item) ? OffPathLoss : 1f; }
            float c = item.MaxCondition > 0f ? MathHelper.Clamp(item.Condition / item.MaxCondition, 0f, 1f) : 1f;
            switch (info.Part)
            {
                case Part.Link: return 0f;
                case Part.Oxygen: return 1f - c * c;
                case Part.Pump:
                case Part.Reactor: return 0.5f * (1f - c);
                default: return 1f - c;
            }
        }

        /// <summary>
        /// Outside damage control: how much of vanilla's damage-based priority the device keeps (0.5-1). One that
        /// still works fully (a worn junction box) waits behind one that is losing output at the same damage.
        /// </summary>
        public static float Urgency(Item item)
        {
            if (item == null || item.MaxCondition <= 0f) { return 1f; }
            float damage = 1f - MathHelper.Clamp(item.Condition / item.MaxCondition, 0f, 1f);
            if (damage <= 0.001f) { return 1f; }
            return MathHelper.Clamp(0.5f + 0.5f * Loss(item) / damage, 0.5f, 1f);
        }

        /// <summary>A critical device that is out (on the supply path, for junction boxes and batteries) is waiting.</summary>
        public static bool HasOutage => outages.Count > 0;

        /// <summary>
        /// Option B (triage): the device in hand works again (≥ 30% and most of its function back: an oxygen generator
        /// only at 50%, its output falls with condition squared) while another critical device this bot can fix is still
        /// out, nobody is on it and it ranks higher now: claims and returns it (null = finish this one). The device in
        /// hand is set aside for this bot until nothing is out any more.
        /// </summary>
        public static Item NextOutage(Item current, Character bot, AIObjectiveRepairItems repairs)
        {
            if (outages.Count == 0 || current.ConditionPercentage < TriageCondition || !IsCritical(current) || Loss(current) >= FailingLoss) { return null; }
            double now = Timing.TotalTime;
            float currentWeight = -1f;
            Item best = null;
            float bestWeight = 0f;
            foreach (var item in outages)
            {
                if (item == current || item.Removed || item.Condition > 0f || !repairs.Targets.Contains(item)) { continue; }
                if (item.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != bot)) { continue; }
                if (claims.TryGetValue(item, out var claim) && claim.Bot != bot && !claim.Bot.IsDead && now - claim.Time < ClaimTime) { continue; }
                if (currentWeight < 0f) { currentWeight = ItemWeight(current); }
                float weight = ItemWeight(item);
                if (weight > currentWeight && weight > bestWeight)
                {
                    best = item;
                    bestWeight = weight;
                }
            }
            if (best != null)
            {
                claims[best] = (bot, now);
                deferred[(bot, current)] = now + DeferTime;
            }
            return best;
        }

        /// <summary>Set aside by this bot to get a device that was out running first; it comes back once none is out.</summary>
        public static bool IsDeferred(Item item, Character bot) =>
            outages.Count > 0 && deferred.TryGetValue((bot, item), out double until) && Timing.TotalTime < until;

        public static bool Covers(AIObjectiveRepairItems repair, Item item) =>
            repair.RelevantSkill.IsEmpty || item.Repairables.Any(r => r.RequiredSkills.Any(s => s.Identifier == repair.RelevantSkill));

        public static float Success(Character bot, Item item) => item.Repairables.Average(r => r.DegreeOfSuccess(bot));

        public static int Ring(Hull hull) => hull != null && rings.TryGetValue(hull, out int ring) ? ring : -1;

        private static float RingWeight(Hull hull)
        {
            int ring = Ring(hull);
            return ring < 0 ? MinWeight : Math.Max(MinWeight, (float)Math.Pow(RingFalloff, ring));
        }

        /// <summary>
        /// Power flows reactor → junction boxes/batteries → pumps → oxygen; the rest of the critical devices after.
        /// A dead junction box/battery that feeds no cut-off pump or oxygen generator isn't part of that chain.
        /// </summary>
        private static float ChainWeight(Item item)
        {
            switch (Describe(item).Part)
            {
                case Part.Reactor: return 1f;
                case Part.Link: return item.Condition <= 0f && !supplyPath.Contains(item) ? 0f : 0.75f;
                case Part.Pump: return 0.5f;
                case Part.Oxygen: return 0.25f;
                default: return 0f;
            }
        }

        /// <summary>Under water and losing condition there (junction boxes, batteries, engines…); the reactor works at any condition.</summary>
        private static bool Submerged(Item item)
        {
            if (!item.InWater || IsReactor(item)) { return false; }
            if (!waterDecay.TryGetValue(item.Prefab, out bool decays))
            {
                decays = item.GetStatusEffectsOfType(ActionType.InWater).Any(e => e.ReducesItemCondition()) ||
                    item.Components.Any(c => c.statusEffectLists != null && c.statusEffectLists.TryGetValue(ActionType.InWater, out var effects) && effects.Any(e => e.ReducesItemCondition()));
                waterDecay[item.Prefab] = decays;
            }
            return decays;
        }

        /// <summary>
        /// Corroding under water in a room that gets pumped out (not a ballast/wet room): a repair now only lasts until
        /// the water eats it again, an endless loop while the leaks stay open. It waits for the pumps, except a broken
        /// critical device once every breach is sealed (it may be what powers the pumps).
        /// </summary>
        public static bool WaitsForPumps(Item item) =>
            Submerged(item) && item.CurrentHull is Hull hull && !hull.IsWetRoom && !(Breaches == 0 && item.Condition <= 0f && IsCritical(item));

        /// <summary>
        /// Restoring it goes ahead of the leaks once the base is sealed: a critical device that isn't waiting for the
        /// pumps; while breaches elsewhere still let water in, only one that lost most of its function (a dead junction
        /// box on the supply path, a pump that is out, an oxygen generator at half condition; a worn but working battery
        /// can wait until the hull is sealed).
        /// </summary>
        public static bool NeedsRestoring(Item item) =>
            IsCritical(item) && !WaitsForPumps(item) && (Breaches == 0 || Loss(item) >= FailingLoss);

        /// <summary>
        /// Ordering weight (0-1] for a leak or device: the base first, then outward. Devices: every critical system
        /// (0.55-1) before any minor device (≤ 0.3); within the critical tier half comes from the function the device
        /// lost (<see cref="Loss"/>), half from the power chain (reactor, distribution, pumps, oxygen) and ring distance.
        /// Submerged electronics wait until the room is pumped out.
        /// </summary>
        public static float Weight(AIObjective objective)
        {
            switch (objective)
            {
                case AIObjectiveFixLeak fix when fix.Leak != null:
                    return fix.Leak.linkedTo.OfType<Hull>().Select(RingWeight).DefaultIfEmpty(MinWeight).Max();
                case AIObjectiveRepairItem repair when repair.Item != null:
                    return ItemWeight(repair.Item);
                default:
                    return 1f;
            }
        }

        private static float ItemWeight(Item item)
        {
            // Without reactor power or battery reserve nothing else keeps running.
            if (ReactorUrgent && IsReactor(item)) { return 1f; }
            float ring = RingWeight(item.CurrentHull);
            float weight = IsCritical(item)
                ? CriticalFloor + (1f - CriticalFloor) * (LossShare * Loss(item) + (1f - LossShare) * (ChainShare * ChainWeight(item) + (1f - ChainShare) * ring))
                : MinorWeight * ring;
            if (Submerged(item)) { weight *= SubmergedFactor; }
            return ReactorUrgent ? weight * 0.7f : weight;
        }
    }
}
