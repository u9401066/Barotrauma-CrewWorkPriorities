// 2.23.0 K1 (SPEC-2.23.0 §1): reading the station's power from vanilla's own grids (Powered.Grids and each device's draw, as
// UpdatePower left them this frame; Ref R212): what each grid's sources give and its devices and batteries draw. Relays,
// distributors and batteries are one-way links between the grids (StationPower.Links.cs); what they bring where is
// StationPower.Solve.cs. A docked sub's grid is another grid, or the same one when the ports are wired straight.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The station's power systems read from the live grids.</summary>
    internal static partial class StationPower
    {
        /// <summary>Grids of our station that hang together, and their verdict.</summary>
        internal sealed class PowerSystem
        {
            /// <summary>The numbers: of the shortest grid with all that feeds it, else of the station's grids with what feeds them.</summary>
            public PowerFacts Facts;
            /// <summary>The verdict, and the kW missing.</summary>
            public PowerVerdict Verdict;
            public float ShortKw;
            /// <summary>The sources without fuel, broken or stopped, without a wire; and the batteries and loads without a wire.</summary>
            public readonly List<Item> Dry = new List<Item>(), Down = new List<Item>(), Loose = new List<Item>();
            /// <summary>What the devices draw, by name (the ones that may be switched off for a while).</summary>
            public readonly Dictionary<string, (float Kw, int Count)> Optional = new Dictionary<string, (float, int)>();
            /// <summary>Every load that hangs together with it, to know whether a starved one is here.</summary>
            public readonly HashSet<Item> Loads = new HashSet<Item>();
            /// <summary>The shortest grid's devices on our station (empty: nothing is short).</summary>
            public readonly List<Item> TightLoads = new List<Item>();
            /// <summary>Nothing feeds the shortest grid while the station has a source elsewhere; the starved diagnosis found no wire to any either.</summary>
            public bool Cut, NoWire;
            /// <summary>A distributor is on the way: how much it lets through isn't known.</summary>
            public bool Vague;
            /// <summary>The shortest grid is the docked sub's, fed by ours: the sub draws the station down.</summary>
            public bool Drained;
            /// <summary>A grid without power was left to the answers of its broken box, open relay or switch.</summary>
            public bool Others;
            /// <summary>The station's broken boxes and relays while something is short: until they are whole nobody knows what is missing.</summary>
            public readonly List<Item> BrokenBoxes = new List<Item>();
            /// <summary>What sources of the station have left on grids that don't feed the shortest one (kW).</summary>
            public float SpareKw;
            /// <summary>The batteries that hold the power back (empty: they don't), their charging as set (%), and the setting that would do (0: none).</summary>
            public readonly List<Item> Batteries = new List<Item>();
            public int SetPercent, RatePercent;
            /// <summary>The relay whose limit holds the power back (null: none), and that limit (kW).</summary>
            public Item Relay;
            public float RelayKw;
            /// <summary>How long what the batteries hold covers what is missing (min).</summary>
            public float TightMinutes = float.PositiveInfinity;
            /// <summary>The crowded grid (kW): what it gets, its devices and its batteries draw; those batteries; the setting that fits (-1: none).</summary>
            public float CrowdRunning, CrowdLoad, CrowdRecharge;
            public readonly List<Item> CrowdBatteries = new List<Item>();
            public int CrowdPercent = -1;
            /// <summary>Its running reactors the crew doesn't run (our station's), and a device starving on it (null: none).</summary>
            public readonly List<Item> PlayersReactors = new List<Item>();
            public Item Starving;
            /// <summary>The trouble and its remedy in words, made once per reading (<see cref="Full"/>), and who does it.</summary>
            public Worded? Text;
            public HouseBy By;
            /// <summary>2.26.2: the first step somebody sees to, and the first only a player can do (the manager's report).</summary>
            public Worded Fix, Ask;
        }

        /// <summary>The systems our station has a part in, the worst first; what has no grid at all goes to the biggest.</summary>
        private static List<PowerSystem> Read(Submarine station)
        {
            Forget();
            var lost = new PowerSystem();
            foreach (var p in Powered.PoweredList) { Count(p, station, lost); }
            var list = Solve().OrderByDescending(s => s.Facts.Load).ToList();
            if (lost.Dry.Count + lost.Down.Count + lost.Loose.Count > 0)
            {
                if (list.Count == 0) { list.Add(lost); }
                else { Merge(list[0], lost); }
            }
            foreach (var s in list) { Judge(s, station); }
            Forget();
            return list.OrderByDescending(s => PowerBook.Short(s.Facts) || s.Starving != null).ThenByDescending(s => (int)s.Verdict).ThenByDescending(s => s.ShortKw).ToList();
        }

        /// <summary>One system's verdict from its numbers, and what those can't see.</summary>
        private static void Judge(PowerSystem s, Submarine station)
        {
            s.Verdict = PowerBook.Judge(s.Facts, out s.ShortKw);
            if (s.Cut && s.Loose.Count == 0) { (s.Verdict, s.ShortKw) = (PowerVerdict.Unwired, 0f); }
            // Enough together, too little there, and a distributor's share on the way: the numbers don't say why.
            if (s.Verdict == PowerVerdict.Blocked && s.Vague) { (s.Verdict, s.Starving) = (PowerVerdict.Unclear, s.TightLoads.FirstOrDefault()); }
            // Never "enough" while something on it starves for power (the starved diagnosis' own causes; a broken line and a relay
            // have their own answers). Only over Fine: any other verdict already names what is wrong, and says that one starves.
            if (PowerBook.Short(s.Facts) || s.Verdict == PowerVerdict.RechargeHeavy) { return; }
            s.Starving = s.Loads.FirstOrDefault(i => i.Submarine == station && DamageControl.CauseOf(i) is StarvedCause.Overload or StarvedCause.SourceDown);
            if (s.Starving != null && s.Verdict == PowerVerdict.Fine) { s.Verdict = PowerVerdict.Unclear; }
        }

        /// <summary>
        /// What the sources wired to <paramref name="grid"/> give at most now and what it draws, charging and its relays' own draw
        /// included (kW), by the same count as the verdicts: the wiring help's overload check (PowerWiring.Headroom). A battery is no
        /// source here, nor is anything behind a relay (the docked sub's reactor at the hatch). False: no grid.
        /// </summary>
        internal static bool Capacity(GridInfo grid, out float running, out float draw)
        {
            running = draw = 0f;
            if (grid == null) { return false; }
            Forget();
            var lost = new PowerSystem();
            foreach (var p in Powered.PoweredList) { Count(p, null, lost); }
            var part = PartOf(grid);
            (running, draw) = (part.Running, part.Load + part.Recharge + part.Relayed);
            Forget();
            return true;
        }

        /// <summary>One powered component into the numbers: a source, a battery, a relay, or a device (a junction box is only its grid).</summary>
        private static void Count(Powered p, Submarine station, PowerSystem lost)
        {
            var item = p?.Item;
            if (item == null || item.Removed || item.Submarine == null || item.Connections == null) { return; }
            var (input, output) = Ports(item);
            if (input == null && output == null) { return; }
            bool ours = item.Submarine == station && !WorldState.IsDecor(item) && !item.NonInteractable;
            bool wired = (input != null && input.Recipients.Count > 0) || (output != null && output.Recipients.Count > 0);
            if (p is PowerTransfer transfer)
            {
                if (item.Condition > 0f) { AddRelay(item, transfer, input); }
                else if (ours && wired) { brokenBoxes.Add(item); }
                return;
            }
            if (p is Reactor || (p is PowerContainer && DamageControl.IsFuelGenerator(item)))
            {
                if (output?.Grid == null && !ours) { return; }
                Source(item, p, wired, output?.Grid == null ? null : PartOf(output.Grid), ours, lost);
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
            var part = PartOf(grid);
            part.Ours |= ours;
            part.Matters |= ours && (p is PowerContainer || DamageControl.IsImportantLoad(p));
            if (p is PowerContainer pc)
            {
                AddBattery(item, pc, input, output);
                // The other side of it is a grid of ours too.
                if (output?.Grid != null) { PartOf(output.Grid).Ours |= ours; }
                part.Recharge += input?.Grid == null ? 0f : pc.CurrPowerConsumption;
                return;
            }
            if (input?.Grid == null || p.CurrPowerConsumption <= 0f) { return; }
            float draw = p.CurrPowerConsumption;
            part.Load += draw;
            part.Loads.Add(item);
            if (p is OxygenGenerator or Pump or Steering || !ours) { return; }
            part.Optional.TryGetValue(item.Name, out var had);
            part.Optional[item.Name] = (had.Kw + draw, had.Count + 1);
        }

        /// <summary>
        /// A reactor or fuel generator: running, out of fuel, broken or stopped, or not wired. The docked sub's counts too (the
        /// station's own named first), but its reactor being off is a trouble only while the power doesn't reach.
        /// </summary>
        private static void Source(Item item, Powered p, bool wired, Part part, bool ours, PowerSystem lost)
        {
            float kw = p is Reactor r ? r.MaxPowerOutput : ((PowerContainer)p).MaxOutPut;
            if (part != null)
            {
                part.Ours |= ours;
                part.Matters |= ours;
            }
            if (!wired)
            {
                lost.Facts.Loose += kw;
                lost.Facts.LooseCount++;
                lost.Loose.Add(item);
                return;
            }
            bool dry = item.Condition > 0f && !HasFuel(item, p);
            if (dry || item.Condition <= 0f || !Gives(p))
            {
                var list = dry ? part?.DryItems ?? lost.Dry : part?.DownItems ?? lost.Down;
                list.Insert(ours ? 0 : list.Count, item);
                int one = ours ? 1 : 0;
                if (part == null)
                {
                    if (dry) { (lost.Facts.Dry, lost.Facts.DryCount) = (lost.Facts.Dry + kw, lost.Facts.DryCount + one); }
                    else { (lost.Facts.Down, lost.Facts.DownCount) = (lost.Facts.Down + kw, lost.Facts.DownCount + one); }
                }
                else if (dry) { (part.Dry, part.DryCount) = (part.Dry + kw, part.DryCount + one); }
                else { (part.Down, part.DownCount) = (part.Down + kw, part.DownCount + one); }
                return;
            }
            if (part == null) { return; }
            part.Running += kw;
            if (ours) { part.OwnRunning += kw; }
            if (p is Reactor && !WorldState.IsCrewSub(item.Submarine)) { part.PlayersReactors.Add(item); }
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
    }
}
