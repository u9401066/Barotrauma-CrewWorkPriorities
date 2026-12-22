// 2.23.0 K1 (second review of the station power): the grids of one read and the one-way links between them. Vanilla's relay gives
// power at power_out only (Ref R213: RelayComponent.MinMaxPowerOut), so a docked sub on the output side of the hatch's relay draws
// from the station and never feeds it; a distributor gives each output a share a player sets; a battery gives at its output.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The station's power: the grids and links of one read.</summary>
    internal static partial class StationPower
    {
        /// <summary>One of vanilla's grids while reading.</summary>
        private sealed class Part
        {
            /// <summary>Its place in the net.</summary>
            public int Index;
            /// <summary>What its sources give, the dry ones and the stopped ones would, and what its devices draw (kW).</summary>
            public float Running, Dry, Down, Load;
            /// <summary>What vanilla has its batteries and relays draw this frame (kW), and what its sources of our station give.</summary>
            public float Recharge, Relayed, OwnRunning;
            /// <summary>A device, battery or source of our station is on it; one that matters (not only lamps); it is behind a distributor.</summary>
            public bool Ours, Matters, Vague;
            /// <summary>The station's own dry and stopped sources.</summary>
            public int DryCount, DownCount;
            /// <summary>The dry and stopped sources (ours first), the devices, and the running reactors the crew doesn't run.</summary>
            public readonly List<Item> DryItems = new List<Item>(), DownItems = new List<Item>(), Loads = new List<Item>(), PlayersReactors = new List<Item>();
            /// <summary>What may be switched off for a while, by name.</summary>
            public readonly Dictionary<string, (float Kw, int Count)> Optional = new Dictionary<string, (float, int)>();

            /// <summary>What all its wired sources would give (kW).</summary>
            public float Sources => Running + Dry + Down;
        }

        /// <summary>A relay, a distributor's output or a battery: one way from a grid to another.</summary>
        private sealed class Link
        {
            /// <summary>The item.</summary>
            public Item Item;
            /// <summary>Where it draws and where it gives (null: nowhere).</summary>
            public Part In, Out;
            /// <summary>It stores: what it passes on is its charging.</summary>
            public bool Battery;
            /// <summary>Its limit (kW): a relay's MaxPower, a battery's most output, <see cref="NoLimit"/> for a distributor.</summary>
            public float Most;
            /// <summary>A battery's charging as set (0..1) and at most (kW), and its efficiency.</summary>
            public float Set, MaxRate, Efficiency = 1f;
            /// <summary>The charging grows with the square of the setting (a supercapacitor).</summary>
            public bool Exponential;
            /// <summary>What a battery draws now (kW), and holds and can give at full output (kW·min, the last tenth left out).</summary>
            public float Draw, Usable;

            /// <summary>A battery's charging (kW) at a setting (0..1).</summary>
            public float Rate(float set) => (Exponential ? set * set : set) * MaxRate;
        }

        /// <summary>No limit known (kW).</summary>
        private const float NoLimit = 1e6f;

        /// <summary>The grids, vanilla's grid each one is, and the links between them (this read only).</summary>
        private static readonly List<Part> parts = new List<Part>();
        private static readonly Dictionary<GridInfo, Part> partOf = new Dictionary<GridInfo, Part>();
        private static readonly List<Link> links = new List<Link>();
        /// <summary>The station's broken junction boxes, relays and distributors with wires on them (this read only).</summary>
        private static readonly List<Item> brokenBoxes = new List<Item>();

        /// <summary>Nothing of a read is kept.</summary>
        private static void Forget()
        {
            parts.Clear();
            partOf.Clear();
            links.Clear();
            brokenBoxes.Clear();
        }

        /// <summary>The part a grid is (made on first sight).</summary>
        private static Part PartOf(GridInfo grid)
        {
            if (!partOf.TryGetValue(grid, out var part))
            {
                partOf[grid] = part = new Part { Index = parts.Count };
                parts.Add(part);
            }
            return part;
        }

        /// <summary>A relay that passes power, or a distributor: one link per output (its share isn't known here, so what is behind it is vague).</summary>
        private static void AddRelay(Item item, PowerTransfer transfer, Connection input)
        {
            if (input?.Grid == null || !transfer.CanTransfer) { return; }
            var relay = transfer as RelayComponent;
            if (relay != null ? !relay.IsOn : transfer is not PowerDistributor) { return; }
            var from = PartOf(input.Grid);
            from.Relayed += Math.Max(0f, transfer.CurrPowerConsumption);
            foreach (var c in item.Connections)
            {
                if (!c.IsPower || !c.IsOutput || c.Grid == null || c.Grid == input.Grid) { continue; }
                var to = PartOf(c.Grid);
                to.Vague |= relay == null;
                links.Add(new Link { Item = item, In = from, Out = to, Most = relay?.MaxPower ?? NoLimit });
            }
        }

        /// <summary>A working battery; one whose output is off or not wired only draws.</summary>
        private static void AddBattery(Item item, PowerContainer pc, Connection input, Connection output)
        {
            if (item.Condition <= 0f) { return; }
            links.Add(new Link
            {
                Item = item,
                Battery = true,
                In = input?.Grid == null ? null : PartOf(input.Grid),
                Out = output?.Grid == null || pc.OutputDisabled ? null : PartOf(output.Grid),
                Most = pc.MaxOutPut,
                Set = pc.RechargeRatio,
                MaxRate = pc.MaxRechargeSpeed,
                Efficiency = Math.Max(0.01f, pc.Efficiency),
                Exponential = pc.ExponentialRechargeSpeed,
                Draw = Math.Max(0f, pc.CurrPowerConsumption),
                Usable = Math.Max(0f, pc.Charge - 0.1f * pc.Capacity),
            });
        }
    }
}
