using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Damage control after a disaster (reactor destroyed, hull breached, flooding): revive the downed first, then
    /// whatever is lost soonest by its clock (a pool of dry rooms filling, the sub's buoyancy, power, a meltdown, air;
    /// <see cref="Dispatch"/> gives out the jobs). 2.17.1's base-first order (seal a dry base, then reclaim outward) was
    /// deleted in 2.22.4 (D1); the rooms' rings from the base remain only as the A5/A6 distance weight (P1).
    /// </summary>
    internal static partial class DamageControl
    {
        internal static Module Register() => new Module("損管") { Reset = Reset, Sections = new[] { new SettingsSection("Crisis", Settings.Load) } };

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
        // Vanilla bots never touch a reactor the player used last; only this flag says so.
        private static readonly MethodInfo WasPlayerSetter = AccessTools.PropertySetter(typeof(Reactor), nameof(Reactor.LastUserWasPlayer));
        private static readonly Identifier FuelTag = "reactorfuel".ToIdentifier();
        /// <summary>Vanilla bots at or below this degree of success never load a fuel rod (ReactorBase refuelLimit).</summary>
        internal const float RefuelSkill = 0.3f;

        private static ref double lastTrigger => ref Mine.lastTrigger;
        private static ref double lastFlood => ref Mine.lastFlood;
        private static Dictionary<Hull, int> rings => Mine.rings;
        private static HashSet<Item> emergency => Mine.emergency;
        private static Dictionary<Item, ReactorNeed> reactorNeeds => Mine.reactorNeeds;
        private static Dictionary<Item, Character> reactorHands => Mine.reactorHands;
        private static readonly Dictionary<ItemPrefab, bool> waterDecay = new Dictionary<ItemPrefab, bool>();
        private static ref bool fuelAboard => ref Mine.fuelAboard;

        private enum Part { Other, Reactor, Link, Pump, Oxygen }

        /// <summary>What a device is, looked up once per prefab (priority checks run every frame for every bot).</summary>
        private sealed class DeviceInfo
        {
            public Part Part;
            public bool Critical;
            /// <summary>Fixed battery/supercapacitor (a battery cell in a toolbox doesn't power the sub).</summary>
            public bool Battery;
        }
        private static Dictionary<ItemPrefab, DeviceInfo> devices => Mine.devices;

        // Power grid of the crew sub, collected by ScanPower for the supply-path analysis.
        private static List<Item> batteries => Mine.batteries;
        private static List<Item> loads => Mine.loads;
        private static List<Item> bridges => Mine.bridges;
        private static List<Item> brokenLinks => Mine.brokenLinks;
        private static HashSet<Item> supplyPath => Mine.supplyPath;
        private static Dictionary<object, object> gridParent => Mine.gridParent;
        private static ref int pathSignature => ref Mine.pathSignature;
        private static ref double nextPathScan => ref Mine.nextPathScan;

        // Triage: critical devices that are out, which bot is on its way to each, and what it left half done for them.
        private static List<Item> outages => Mine.outages;
        private static Dictionary<Item, (Character Bot, double Time)> claims => Mine.claims;
        private static Dictionary<(Character Bot, Item Item), double> deferred => Mine.deferred;

        public static bool Active { get => Mine.Active; private set => Mine.Active = value; }
        /// <summary>
        /// Damage control has ended while a known breach still lets water into a dry room: sealing stays ahead of routine
        /// repairs until it is sealed, for at most <see cref="TailLimit"/> seconds (<see cref="Dispatch.TailRank(AIObjective, float)"/>;
        /// live run 128, breachorder fire: the last breach stayed open for 100 s below a 53 junction box repair).
        /// </summary>
        public static bool SealTail { get => Mine.SealTail; private set => Mine.SealTail = value; }
        private static ref double tailSince => ref Mine.tailSince;
        private const double TailLimit = 300.0;
        /// <summary>The breaches the crew knows of, as of the last refresh.</summary>
        internal static IReadOnlyList<Gap> KnownBreaches { get => Mine.KnownBreaches; private set => Mine.KnownBreaches = value; }
        /// <summary>For the test harness: seconds until damage control ends if nothing starts it again (0: not running).</summary>
        internal static double ActiveLeft => Active ? Math.Max(0, HoldTime - (GameClock.Now - lastTrigger)) : 0;
        public static bool ReactorBroken { get => Mine.ReactorBroken; private set => Mine.ReactorBroken = value; }
        public static int Breaches { get => Mine.Breaches; private set => Mine.Breaches = value; }
        public static int FloodedRooms { get => Mine.FloodedRooms; private set => Mine.FloodedRooms = value; }
        public static int StaleRooms { get => Mine.StaleRooms; private set => Mine.StaleRooms = value; }
        public static bool ReactorOnline { get => Mine.ReactorOnline; private set => Mine.ReactorOnline = value; }
        private static ref bool hasReactor => ref Mine.hasReactor;
        /// <summary>Charge of the working fixed batteries / supercapacitors, 0-1 (-1 = none).</summary>
        public static float Battery { get => Mine.Battery; private set => Mine.Battery = value; }
        /// <summary>No reactor power and too little battery left: restarting the reactor comes first.</summary>
        public static bool ReactorUrgent => hasReactor && !ReactorOnline && Battery < BatteryReserve;
        /// <summary>Pumps and oxygen generators can run (reactor power or some battery charge left).</summary>
        public static bool HasPower => ReactorOnline || Battery > MinPowerCharge;
        /// <summary>No open hull breach lets water into the base.</summary>
        public static bool BaseSealed { get => Mine.BaseSealed; private set => Mine.BaseSealed = value; }
        /// <summary>
        /// Water is getting in: a breach with water pooling behind it, or (damage control) several rooms flooded or no
        /// dry room left. Everyone gets into a diving suit and keeps it on; with a suit a flooded room is safe to work
        /// in instead of a place to flee. Waiting for rooms to fill first left the lockers under water and the bots
        /// without a suit when the pressure turned lethal.
        /// </summary>
        public static bool Flooding { get => Mine.Flooding; private set => Mine.Flooding = value; }
        /// <summary>Everyone into a diving suit: water coming in, or a boss closing in (suited before it rams the hull, not mid-fight).</summary>
        public static bool SuitUp => Flooding || Gunnery.BossActive;
        /// <summary>Why everyone is suiting up, for the logs and lines.</summary>
        public static string SuitReason => Flooding ? "船艙進水" : "大型怪物接近";
        /// <summary>0 = peace, 1 = damage control, 2 = crisis (precious tools and foam grenades allowed).</summary>
        public static int Level { get => Mine.Level; private set => Mine.Level = value; }
        public static string CrisisReason { get => Mine.CrisisReason; private set => Mine.CrisisReason = value; }
        public static double CrisisEnded { get => Mine.CrisisEnded; private set => Mine.CrisisEnded = value; }
        private static ref double lastCrisis => ref Mine.lastCrisis;
        /// <summary>Water volume, time and smoothed net inflow (volume/s) per room, while damage control is on.</summary>
        private static Dictionary<Hull, (float Water, double Time, float Rate)> inflow => Mine.inflow;

        public static void Reset()
        {
            lastTrigger = double.NegativeInfinity;
            lastFlood = double.NegativeInfinity;
            lastCrisis = double.NegativeInfinity;
            CrisisEnded = double.NegativeInfinity;
            TestCrisisUntil = 0.0;
            Level = 0;
            CrisisReason = "";
            inflow.Clear();
            Active = false;
            SealTail = false;
            tailSince = double.NaN;
            KnownBreaches = new List<Gap>();
            Flooding = false;
            BaseSealed = true;
            DoorControl.Reset();
            rings.Clear();
            emergency.Clear();
            ShipFacts.Reactors.Clear();
            reactorNeeds.Clear();
            reactorHands.Clear();
            handSince.Clear();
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
            ResetClocks();
            ResetStation();
        }

        public static void Refresh()
        {
            var hulls = Hull.HullList.Where(h => !h.IsWetRoom && WorldState.IsCrewSub(h.Submarine)).ToList();
            // Only what the crew knows: breaches someone noticed, room levels as last seen.
            var breaches = Gap.GapList.Where(g => ShipFacts.IsBreach(g) && Awareness.Known(Awareness.Kind.Breach, g)).ToList();
            KnownBreaches = breaches;
            ScanPower();
            // 2.22.3 (C0; K4): why each starved important load is starved (diagnosis only).
            StarvedTick();
            Breaches = breaches.Count;
            FloodedRooms = hulls.Count(h => Awareness.Water(h) > FloodedWater);
            StaleRooms = hulls.Count(h => Awareness.Oxygen(h) < LowOxygen);

            double now = GameClock.Now;
            // How long until what is lost, before deciding whether to start (the clocks may start it too).
            UpdateClocks(breaches, now);
            // Single rooms (an airlock after docking, a tiny unventilated hull) aren't a disaster. Nor are breaches into
            // ballast tanks and airlocks while the sub keeps its buoyancy (SealGuard; in play six of them alone started
            // damage control and sent seven bots into a tank with a monster in it).
            int counted = SealGuard.On ? SealGuard.CountedBreaches(DryBreaches, WetBreaches, SealGuard.AtRiskForStart(now)) : Breaches;
            if (ReactorBroken || counted >= BreachThreshold || FloodedRooms >= RoomThreshold || StaleRooms >= RoomThreshold || Dispatch.Activates || Dispatch.AirStarts)
            {
                lastTrigger = now;
            }
            bool wasActive = Active;
            Active = now - lastTrigger < HoldTime;
            UpdateTail(now, wasActive);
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
            BuildThreats();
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
                Log.Line($"[CWP] 進水（破洞 {Breaches}、淹水過半 {FloodedRooms}/{hulls.Count} 間）→ 全員先穿潛水衣，下水照常搶修", Color.Orange);
                Speech.Say(Speech.Anyone(), Talk.Alert, Topic.Damage,
                    $"船艙進水了（破洞 {Breaches} 個、{FloodedRooms} 間淹水過半）！大家先穿潛水衣，下水照常搶修。", "cwpflood", 120f, crew: true);
            }
            UpdateCrisis(hulls, dryBase, now);
            // Our station's own assessment (2.20.6): after the sub's, never mixed into it; the doors read both.
            RefreshStation();
            // 2.22.3 (C0; K3): the flooding compartments and their boundary doors, before the door rules read HoldsOpen.
            PressureDoors.Update();
            DoorControl.Update();
            BuddyAid.Update();
            OutsideRescue.Update();
            Precious.Update();
            FoamGrenades.Update(breaches);
        }

        /// <summary>
        /// The tail after damage control (<see cref="SealTail"/>): a known breach into a dry room, and damage control running
        /// or the tail on for less than <see cref="TailLimit"/> seconds. Breaches in peacetime never start it (damage control
        /// starts at 3 that count: <see cref="SealGuard.CountedBreaches"/>). Checked by cwp:selftest.
        /// </summary>
        internal static bool TailHolds(bool tail, bool active, int dryBreaches, double tailFor) => dryBreaches > 0 && (active || (tail && tailFor < TailLimit));

        private static void UpdateTail(double now, bool wasActive)
        {
            double tailFor = double.IsNaN(tailSince) ? 0 : now - tailSince;
            // With CWP off, vanilla's order as it was (2.22.4, D1: the dispatch can't be turned off any more).
            bool tail = !Active && Config.Enabled && TailHolds(SealTail || wasActive, false, DryBreaches, tailFor);
            if (tail && !SealTail)
            {
                tailSince = now;
                if (Config.IsAuthority) { Log.Line($"[CWP 損管] 損管解除，但還有 {DryBreaches} 個已知破洞通往乾艙 → 封好前補洞照樣排在其他維修前（補洞 56、其他維修最多 55，最多 {TailLimit / 60:0} 分鐘）", Color.LightBlue); }
            }
            else if (!tail && SealTail && !Active && Config.IsAuthority)
            {
                Log.Line(DryBreaches == 0 ? "[CWP 損管] 通往乾艙的破洞封好了 → 回到平時的順序"
                    : !Config.Enabled ? $"[CWP 損管] CWP 關掉了 → 損管解除後的補洞優先結束（還有 {DryBreaches} 個）"
                    : $"[CWP 損管] 損管解除後補洞優先已滿 {TailLimit / 60:0} 分鐘（還有 {DryBreaches} 個）→ 回到平時的順序", Color.LightGreen);
            }
            if (!tail) { tailSince = double.NaN; }
            SealTail = tail;
        }
    }
}
