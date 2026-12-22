// contract 2.22.3 C0 (SPEC-2.22.3 §3.10), frozen; owner after C0: K4. The starved-load diagnosis: for each important load of
// our ships that is on but under-volted, one cause, said on change, counted in the round line and the power domain's Detect
// cell. Diagnosis only: no Need, no offer (2.22.8 acts on it). <ShipFixes starvedwhy>, <ShipFixes brokenlink>.
// Ref R28: Powered.cs (Grids, GridInfo, PowerSourceGroups, UpdatePower, Voltage, MinVoltage, CurrPowerConsumption),
// PowerTransfer.cs (CanTransfer), Signal/RelayComponent.cs (IsOn, a relay's output always registers as a source),
// PowerContainer.cs, Reactor.cs, Signal/Connection.cs (Recipients, IsPower, IsOutput, Grid) @ v1.15.40.0. The physical walk
// and the blocker are in DamageControl.StarvedWalk.cs.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CrewWorkPriorities
{
    /// <summary>Why an important load is starved (2.22.3 §3.10); None when it isn't.</summary>
    internal enum StarvedCause
    {
        /// <summary>Not starved (or not looked at).</summary>
        None = 0,
        /// <summary>沒電源: no source is physically reachable (unwired, or the wire is cut).</summary>
        NoSource,
        /// <summary>電源停了: the live grid's sources give about nothing (reactor off or out of fuel, batteries empty).</summary>
        SourceDown,
        /// <summary>過載: the grid's load is above its power.</summary>
        Overload,
        /// <summary>斷線: a broken junction box, relay or battery (or a tripped one) is the first blocker on the way to a source.</summary>
        BrokenLink,
        /// <summary>繼電器開著: an open relay is the first blocker.</summary>
        RelayOpen,
        /// <summary>不明: none of the above (modded power, for instance).</summary>
        Unknown,
        /// <summary>
        /// 2.22.6.1 (power-4, &lt;ShipFixes switchrelay&gt;): 開關關著（設計）: the first blocker is a relay a player's switch,
        /// lever or button keeps open. Said once in detail; no blackout (not in <see cref="DamageControl.StarvedNow"/>, not in
        /// the round's starved line).
        /// </summary>
        SwitchedOff,
    }

    /// <summary>The starved-load diagnosis of damage control (2.22.3 §3.10): the tick, the cause, the change lines and the round line.</summary>
    internal static partial class DamageControl
    {
        /// <summary>APPROX A18: the grid's load above its power by this factor is an overload (vanilla's voltage is power / load).</summary>
        private const float StarvedOverload = 1.02f;
        /// <summary>APPROX A18: live sources giving less than this (kW) are "down" (reactor off, batteries empty).</summary>
        private const float SourceDownPower = 1f;
        /// <summary>No line in the round's first seconds: vanilla's grids settle after the subs load.</summary>
        private const double StarvedSettleRound = 10.0;
        /// <summary>A cause is said once it has held this long (a pump starting dips the voltage for a moment).</summary>
        private const double StarvedSettleCause = 2.0;
        /// <summary>A load not starved for this long is forgotten: starving again is a new episode with a new line.</summary>
        private const double StarvedForget = 10.0;
        /// <summary>Causes older than this are not answered (the tick stopped: no refresh, switched off).</summary>
        private const double StarvedStale = 3.0;
        /// <summary>The most grids followed through relays from one load (a bound, not a vanilla number).</summary>
        private const int MaxSupplyGrids = 32;

        /// <summary>One important load that is or was just starved: its cause now, since when, and what was said.</summary>
        private sealed class StarvedLoad
        {
            /// <summary>The cause found by the last tick that saw it starved.</summary>
            public StarvedCause Cause;
            /// <summary>When the current cause was first found.</summary>
            public double CauseSince;
            /// <summary>When this starved episode began.</summary>
            public double Since;
            /// <summary>The last tick that saw it starved.</summary>
            public double LastSeen;
            /// <summary>The cause last said in a [CWP 電力] line this episode (None: nothing said yet).</summary>
            public StarvedCause Said;
            /// <summary>The cause's details for the line (load and power, the blocker and its room).</summary>
            public string Detail = "";
            /// <summary>The blocker named for BrokenLink, RelayOpen or a broken source (null for the other causes).</summary>
            public Item Blocker;
            /// <summary>2.22.8 (K3): the reactor among the live grids' sources (SourceDown, Overload), or the dead reactor at the walk's end (null: none).</summary>
            public Item Source;
        }

        /// <summary>The important loads starved now or within <see cref="StarvedForget"/> seconds.</summary>
        private static readonly Dictionary<Item, StarvedLoad> starvedLoads = new Dictionary<Item, StarvedLoad>();
        /// <summary>Every important load the last tick looked at, and whether it was starved then (the live check compares).</summary>
        private static readonly Dictionary<Item, bool> starvedSeen = new Dictionary<Item, bool>();
        /// <summary>The round's said causes per load (the latest one each), for the round line.</summary>
        private static readonly Dictionary<Item, StarvedCause> starvedRound = new Dictionary<Item, StarvedCause>();
        /// <summary>Loads gone from the starved set this tick (reused list).</summary>
        private static readonly List<Item> starvedGone = new List<Item>();
        /// <summary>The grids <see cref="SupplyHasSource"/> has reached (reused).</summary>
        private static readonly HashSet<GridInfo> supplyGrids = new HashSet<GridInfo>();
        /// <summary>The grids still to look at (reused).</summary>
        private static readonly Queue<GridInfo> supplyQueue = new Queue<GridInfo>();
        /// <summary>When the last tick ran (NaN: not since the switch went on or the round began).</summary>
        private static double starvedTickAt = double.NaN;
        /// <summary>The round the counts belong to (WorldState.RoundStart when they were started).</summary>
        private static double starvedRoundOf = double.NaN;

        /// <summary>Once a second from Refresh, after ScanPower: classifies the starved important loads and says each new cause.</summary>
        internal static void StarvedTick()
        {
            if (!Config.IsAuthority) { return; }
            if (starvedRoundOf != WorldState.RoundStart)
            {
                // A new round (WorldState's reset set a new start; DamageControl.Reset is the integrator's): start over.
                starvedRoundOf = WorldState.RoundStart;
                starvedLoads.Clear();
                starvedRound.Clear();
                starvedWalks.Clear();
                starvedTickAt = double.NaN;
            }
            starvedSeen.Clear();
            if (!Fixes.StarvedWhy.On)
            {
                starvedLoads.Clear();
                starvedTickAt = double.NaN;
                return;
            }
            double now = Timing.TotalTime;
            starvedTickAt = now;
            int signature = GridSignature();
            foreach (var powered in Powered.PoweredList)
            {
                var item = powered?.Item;
                if (item == null || item.Removed || !IsImportantLoad(powered) || starvedSeen.ContainsKey(item) || !HomeScope.IsHome(item.Submarine) || WorldState.IsDecor(item)) { continue; }
                bool starved = IsStarved(powered);
                starvedSeen[item] = starved;
                if (starved) { Track(item, signature, now); }
            }
            starvedGone.Clear();
            foreach (var pair in starvedLoads)
            {
                if (pair.Key.Removed || now - pair.Value.LastSeen > StarvedForget) { starvedGone.Add(pair.Key); }
            }
            foreach (var item in starvedGone) { starvedLoads.Remove(item); }
        }

        /// <summary>One starved load this tick: its cause, and the [CWP 電力] line once a new cause has held (not in the round's first seconds).</summary>
        private static void Track(Item item, int signature, double now)
        {
            if (!starvedLoads.TryGetValue(item, out var load))
            {
                starvedLoads[item] = load = new StarvedLoad { Since = now, CauseSince = now };
            }
            var cause = Classify(item, signature, now, out string detail, out var blocker, out var source);
            if (cause != load.Cause)
            {
                load.Cause = cause;
                load.CauseSince = now;
            }
            load.Detail = detail;
            load.Blocker = blocker;
            load.Source = source;
            load.LastSeen = now;
            if (load.Cause == load.Said || now - load.CauseSince < StarvedSettleCause || now - WorldState.RoundStart < StarvedSettleRound) { return; }
            load.Said = load.Cause;
            if (load.Cause == StarvedCause.SwitchedOff)
            {
                // 2.22.6.1 (power-4): by design, not a blackout: one detail line, not counted in the round.
                starvedRound.Remove(item);
                Log.Detail(LogArea.Damage, $"[CWP 電力] {item.Name}（{Awareness.RoomName(item.CurrentHull)}）沒電：{Words(load.Cause)}" +
                    (load.Detail.Length > 0 ? $"（{load.Detail}）" : "") + "，不算缺電", Color.LightGray);
                return;
            }
            starvedRound[item] = load.Cause;
            Log.Key(LogArea.Damage, $"[CWP 電力] {item.Name}（{Awareness.RoomName(item.CurrentHull)}）缺電 {(int)(now - load.Since)} 秒：原因 {Words(load.Cause)}" +
                (load.Detail.Length > 0 ? $"（{load.Detail}）" : ""), Color.Orange);
        }

        /// <summary>
        /// The load is on but under-volted (vanilla's own test of a working device: Voltage below MinVoltage while it draws
        /// power; Ref R28: Powered.cs MinVoltage, Voltage, CurrPowerConsumption). Also the Incidents line's test (2.22.0).
        /// </summary>
        internal static bool IsStarved(Powered powered) =>
            powered != null && powered.IsActive && powered.CurrPowerConsumption > 0.1f && powered.Voltage < powered.MinVoltage;

        /// <summary>An important load (§3.10): a pump, oxygen generator, engine, helm, sonar, turret, fabricator or deconstructor.</summary>
        internal static bool IsImportantLoad(Powered powered) =>
            powered is Pump || powered is OxygenGenerator || powered is Engine || powered is Steering || powered is Sonar ||
            powered is Turret || powered is Fabricator || powered is Deconstructor;

        /// <summary>The cause found for this item's load by the last tick (None: not starved then, switched off, or the tick stopped).</summary>
        internal static StarvedCause CauseOf(Item item) =>
            item != null && StarvedFresh && starvedLoads.TryGetValue(item, out var load) && load.LastSeen == starvedTickAt ? load.Cause : StarvedCause.None;

        /// <summary>The last tick ran within <see cref="StarvedStale"/> seconds, with the switch on (its causes are this second's).</summary>
        internal static bool StarvedFresh => !double.IsNaN(starvedTickAt) && Timing.TotalTime - starvedTickAt <= StarvedStale;

        /// <summary>For the live check: whether the last tick looked at this load and found it starved (null: not looked at).</summary>
        internal static bool? StarvedAtTick(Item item) => item != null && starvedSeen.TryGetValue(item, out bool starved) ? starved : (bool?)null;

        /// <summary>For the live check: since when the load has had its current cause, and the blocker it names (NaN, null: none).</summary>
        internal static (double CauseSince, Item Blocker) StarvedEvidence(Item item) =>
            item != null && starvedLoads.TryGetValue(item, out var load) ? (load.CauseSince, load.Blocker) : (double.NaN, null);

        /// <summary>
        /// How many important loads the last tick found starved (the power domain's Detect count, the recovery's blackout);
        /// 2.22.6.1 (power-4): a load behind a relay a player's switch keeps open is not counted.
        /// </summary>
        internal static int StarvedNow
        {
            get
            {
                if (!StarvedFresh) { return 0; }
                int n = 0;
                foreach (var load in starvedLoads.Values)
                {
                    if (load.LastSeen == starvedTickAt && load.Cause != StarvedCause.SwitchedOff) { n++; }
                }
                return n;
            }
        }

        /// <summary>The round's line ("缺電：k 台（沒電源 a、電源停 b、過載 c、斷線 d、繼電器 e、不明 f）"); null when none or switched off.</summary>
        internal static string StarvedRoundLine()
        {
            if (!Fixes.StarvedWhy.On || starvedRound.Count == 0 || starvedRoundOf != WorldState.RoundStart) { return null; }
            var counts = new int[(int)StarvedCause.SwitchedOff + 1];
            foreach (var cause in starvedRound.Values) { counts[(int)cause]++; }
            return $"[CWP 回合] 缺電：{starvedRound.Count} 台（沒電源 {counts[(int)StarvedCause.NoSource]}、電源停 {counts[(int)StarvedCause.SourceDown]}、" +
                $"過載 {counts[(int)StarvedCause.Overload]}、斷線 {counts[(int)StarvedCause.BrokenLink]}、繼電器 {counts[(int)StarvedCause.RelayOpen]}、" +
                $"不明 {counts[(int)StarvedCause.Unknown]}）";
        }

        /// <summary>A cause in the log's words (沒電源, 電源停了, 過載, 斷線, 繼電器開著, 不明).</summary>
        internal static string Words(StarvedCause cause) => cause switch
        {
            StarvedCause.NoSource => "沒電源",
            StarvedCause.SourceDown => "電源停了",
            StarvedCause.Overload => "過載",
            StarvedCause.BrokenLink => "斷線",
            StarvedCause.RelayOpen => "繼電器開著",
            StarvedCause.Unknown => "不明",
            StarvedCause.SwitchedOff => "開關關著（設計）",
            _ => "沒缺電",
        };

        /// <summary>
        /// The cause, first match wins (§3.10): with no live source, the first blocker on the shortest physical way to one
        /// (BrokenLink, RelayOpen; a dead reactor is SourceDown) or none reachable at all (NoSource); live sources giving under
        /// 1 kW (SourceDown); load above power × 1.02 (Overload); else Unknown.
        /// </summary>
        private static StarvedCause Classify(Item item, int signature, double now, out string detail, out Item blocker, out Item source)
        {
            detail = "";
            blocker = null;
            source = null;
            var input = PowerInput(item);
            var grid = input?.Grid;
            bool reactor = false, battery = false;
            float sourcePower = 0f;
            Item fuelGenerator = null;
            bool live = grid != null && SupplyHasSource(grid, out reactor, out battery, out sourcePower, out fuelGenerator, out source);
            if (!live)
            {
                var walk = WalkFrom(item, input, signature, now);
                if (walk.Reached)
                {
                    var cause = FirstBlocker(walk.Path, out blocker, out detail);
                    if (cause == StarvedCause.SourceDown && blocker?.GetComponent<Reactor>() != null) { source = blocker; }
                    if (cause != StarvedCause.None) { return cause; }
                    detail = "接得到電源，路上沒有壞掉或開著的";
                    return StarvedCause.Unknown;
                }
                if (walk.Complete)
                {
                    detail = input == null ? "沒有電源接頭" : "接不到任何電源";
                    return StarvedCause.NoSource;
                }
                detail = "線路太長，沒有走完";
                return StarvedCause.Unknown;
            }
            if (grid.Power < SourceDownPower && sourcePower < SourceDownPower)
            {
                // 2.22.6.1 (power-3): a fuel generator is named as one (its fuel, its room), not as an empty battery; it is the blocker.
                detail = (reactor ? "反應爐沒在發電" : fuelGenerator != null ? FuelGeneratorWords(fuelGenerator) : battery ? "電池沒電" : "電源沒有出力") + $"，供電 {Kw(grid.Power)} kW";
                blocker = reactor ? null : fuelGenerator;
                return StarvedCause.SourceDown;
            }
            if (grid.Load > grid.Power * StarvedOverload)
            {
                detail = $"負載 {Kw(grid.Load)} > 供電 {Kw(grid.Power)} kW";
                return StarvedCause.Overload;
            }
            detail = $"負載 {Kw(grid.Load)}、供電 {Kw(grid.Power)} kW";
            return StarvedCause.Unknown;
        }

        /// <summary>
        /// The load's grid, and every grid feeding it through a relay that passes power now (its output in the grid; on, not
        /// broken, not tripped), hold a real source: a reactor, a battery or another generator's output. A relay always lists
        /// its output as a source in vanilla, so relays don't count; vanilla's PowerSourceGroups membership counts too.
        /// <paramref name="sourcePower"/>: the most power any grid with a source has (kW). <paramref name="fuelGenerator"/>
        /// (2.22.6.1, power-3): the first fuel generator among the sources (<see cref="IsFuelGenerator"/>; not a battery then).
        /// <paramref name="reactorItem"/> (2.22.8, K3): the first reactor among them (null: none).
        /// </summary>
        private static bool SupplyHasSource(GridInfo start, out bool reactor, out bool battery, out float sourcePower, out Item fuelGenerator, out Item reactorItem)
        {
            reactor = battery = false;
            sourcePower = 0f;
            fuelGenerator = null;
            reactorItem = null;
            bool found = false;
            supplyGrids.Clear();
            supplyQueue.Clear();
            supplyGrids.Add(start);
            supplyQueue.Enqueue(start);
            while (supplyQueue.Count > 0)
            {
                var grid = supplyQueue.Dequeue();
                bool here = false;
                foreach (var c in grid.Connections)
                {
                    var owner = c?.Item;
                    if (owner == null || !c.IsPower || !c.IsOutput) { continue; }
                    if (IsSource(owner))
                    {
                        here = true;
                        if (owner.GetComponent<Reactor>() != null)
                        {
                            reactor = true;
                            reactorItem ??= owner;
                        }
                        if (IsFuelGenerator(owner)) { fuelGenerator ??= owner; }
                        else { battery |= owner.GetComponent<PowerContainer>() != null; }
                    }
                    else if (owner.GetComponent<RelayComponent>() is RelayComponent relay && Conducts(owner, relay) && owner.Connections != null)
                    {
                        foreach (var other in owner.Connections)
                        {
                            if (other.IsPower && !other.IsOutput && other.Grid != null && supplyGrids.Count < MaxSupplyGrids && supplyGrids.Add(other.Grid))
                            {
                                supplyQueue.Enqueue(other.Grid);
                            }
                        }
                    }
                }
                foreach (var group in grid.PowerSourceGroups.Values)
                {
                    foreach (var c in group.Connections)
                    {
                        if (c?.Item != null && c.Item.GetComponent<PowerTransfer>() == null) { here = true; }
                    }
                }
                if (here)
                {
                    found = true;
                    sourcePower = Math.Max(sourcePower, grid.Power);
                }
            }
            return found;
        }

        /// <summary>A relay passes power now: switched on, not tripped and above the broken line (Ref R28: RelayComponent.cs IsOn).</summary>
        private static bool Conducts(Item item, RelayComponent relay) => relay.IsOn && relay.CanTransfer && !Broken(item);

        /// <summary>The load's power input: its power connection that isn't an output (null: none).</summary>
        private static Connection PowerInput(Item item)
        {
            if (item.Connections == null) { return null; }
            foreach (var c in item.Connections)
            {
                if (c.IsPower && !c.IsOutput) { return c; }
            }
            return null;
        }

        /// <summary>
        /// A signature of vanilla's grids: a grid gets a new random id whenever its wiring, a broken link or a docking changes
        /// it (Ref R28: Powered.cs UpdateGrids, PropagateGrid), so the physical walks are kept while nothing changed.
        /// </summary>
        private static int GridSignature()
        {
            int xor = 0, sum = 0;
            foreach (var id in Powered.Grids.Keys)
            {
                xor ^= id;
                sum = unchecked(sum + id);
            }
            return unchecked(Powered.Grids.Count * 31 + xor * 17 + sum);
        }

        /// <summary>The broken link this item is cut off its power by (null: none, or another cause); 2.25.2, a gun's capacitor (PowerFeed.Guns.cs).</summary>
        internal static Item BrokenLinkOf(Item item, double now) =>
            Classify(item, GridSignature(), now, out _, out var blocker, out _) == StarvedCause.BrokenLink && blocker != null && !blocker.Removed && Broken(blocker) ? blocker : null;

        /// <summary>A power figure for a line, in whole kW.</summary>
        private static string Kw(float kw) => kw.ToString("0", CultureInfo.InvariantCulture);
    }
}
