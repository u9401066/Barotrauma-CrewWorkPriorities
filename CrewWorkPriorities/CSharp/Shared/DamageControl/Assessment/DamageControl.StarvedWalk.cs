// 2.22.3 (K4, SPEC-2.22.3 §3.10): the starved-load diagnosis' physical walk, split from DamageControl.Starved.cs for length.
// Ref R28: Signal/Connection.cs (Recipients: the wires' other ends), Powered.cs (ValidPowerConnection: an item at Condition 0,
// a PowerTransfer that can't transfer, and every wire's direction decide vanilla's grids; the walk ignores all three on
// purpose), PowerTransfer.cs (CanTransfer), Signal/RelayComponent.cs (IsOn) @ v1.15.40.0.
using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The starved-load diagnosis' physical walk (2.22.3 §3.10): from a load's power input along the wires, through junction
    /// boxes and relays whatever their state, to the nearest source; then the first blocker on that way.
    /// </summary>
    internal static partial class DamageControl
    {
        /// <summary>At most this many connections are looked at per load (a bound for modded wiring; past it the cause is 不明).</summary>
        private const int WalkLimit = 400;
        /// <summary>A load's walk is redone at most this often (and only when vanilla's grids changed).</summary>
        private const double WalkEvery = 3.0;

        /// <summary>One load's last walk: whether a source was reached, whether every wire was followed, and the way to it.</summary>
        private sealed class PowerWalk
        {
            /// <summary>The grid signature it was made at.</summary>
            public int Signature;
            /// <summary>When it was made.</summary>
            public double At;
            /// <summary>A source was reached.</summary>
            public bool Reached;
            /// <summary>The walk ended on its own (a source, or nothing more to follow), not at <see cref="WalkLimit"/>.</summary>
            public bool Complete;
            /// <summary>The items on the shortest way, from the one next to the load to the source (the load itself left out).</summary>
            public readonly List<Item> Path = new List<Item>();
        }

        /// <summary>Each starved load's last walk (kept while the grids don't change; cleared with the round).</summary>
        private static readonly Dictionary<Item, PowerWalk> starvedWalks = new Dictionary<Item, PowerWalk>();
        /// <summary>The walk's breadth-first tree: each reached connection and the one it was reached from (reused).</summary>
        private static readonly Dictionary<Connection, Connection> walkFrom = new Dictionary<Connection, Connection>();
        /// <summary>The walk's queue (reused).</summary>
        private static readonly Queue<Connection> walkQueue = new Queue<Connection>();
        /// <summary>Whether items of a prefab are power sources (looked up once per prefab).</summary>
        private static readonly Dictionary<ItemPrefab, bool> sourcePrefabs = new Dictionary<ItemPrefab, bool>();

        /// <summary>
        /// The load's walk: kept while vanilla's grids are unchanged, redone at most every <see cref="WalkEvery"/> seconds.
        /// Breadth first over the wires (each connection's recipients) and across the power connections of every item with a
        /// PowerTransfer (junction boxes, relays), ignoring condition, relay state and wire direction, until a source's output.
        /// </summary>
        private static PowerWalk WalkFrom(Item load, Connection input, int signature, double now)
        {
            if (starvedWalks.TryGetValue(load, out var walk) && (walk.Signature == signature || now - walk.At < WalkEvery)) { return walk; }
            if (walk == null) { starvedWalks[load] = walk = new PowerWalk(); }
            walk.Signature = signature;
            walk.At = now;
            walk.Reached = false;
            walk.Complete = true;
            walk.Path.Clear();
            if (input == null) { return walk; }
            walkFrom.Clear();
            walkQueue.Clear();
            walkFrom[input] = null;
            walkQueue.Enqueue(input);
            Connection reached = null;
            int looked = 0;
            while (walkQueue.Count > 0 && looked < WalkLimit)
            {
                var c = walkQueue.Dequeue();
                looked++;
                var owner = c.Item;
                if (owner != load && c.IsOutput && IsSource(owner))
                {
                    reached = c;
                    break;
                }
                foreach (var r in c.Recipients) { Enqueue(c, r); }
                if (owner == load || owner.Connections == null || owner.GetComponent<PowerTransfer>() == null) { continue; }
                foreach (var other in owner.Connections) { Enqueue(c, other); }
            }
            walk.Reached = reached != null;
            walk.Complete = walk.Reached || walkQueue.Count == 0;
            for (var c = reached; c != null; c = walkFrom.TryGetValue(c, out var back) ? back : null)
            {
                if (c.Item != load && (walk.Path.Count == 0 || walk.Path[walk.Path.Count - 1] != c.Item)) { walk.Path.Add(c.Item); }
            }
            walk.Path.Reverse();
            return walk;
        }

        /// <summary>Queues a power connection of a present item not reached yet, remembering where it was reached from.</summary>
        private static void Enqueue(Connection from, Connection next)
        {
            if (next?.Item == null || next.Item.Removed || !next.IsPower || walkFrom.ContainsKey(next)) { return; }
            walkFrom[next] = from;
            walkQueue.Enqueue(next);
        }

        /// <summary>
        /// The first blocker on the way from the load (§3.10): an item at or below &lt;ShipFixes brokenlink&gt; (BrokenLink; a
        /// dead reactor at the end is SourceDown), an open relay (RelayOpen), a PowerTransfer that can't transfer (BrokenLink,
        /// tripped). None when nothing on the way blocks.
        /// </summary>
        private static StarvedCause FirstBlocker(List<Item> path, out Item blocker, out string detail)
        {
            foreach (var item in path)
            {
                blocker = item;
                string room = Awareness.RoomName(item.CurrentHull);
                if (Broken(item))
                {
                    detail = $"{item.Name} 損壞，在 {room}";
                    return item.GetComponent<Reactor>() != null ? StarvedCause.SourceDown : StarvedCause.BrokenLink;
                }
                var transfer = item.GetComponent<PowerTransfer>();
                if (transfer is RelayComponent relay && !relay.IsOn)
                {
                    // 2.22.6.1 (power-4, <ShipFixes switchrelay>): a relay a player's switch works is open by design.
                    if (Fixes.SwitchRelay.On && SwitchOf(item) is Item control)
                    {
                        detail = $"{item.Name} 由 {control.Name} 控制，在 {room}";
                        return StarvedCause.SwitchedOff;
                    }
                    detail = $"{item.Name}，在 {room}";
                    return StarvedCause.RelayOpen;
                }
                if (transfer != null && !transfer.CanTransfer)
                {
                    detail = $"{item.Name} 跳脫，在 {room}";
                    return StarvedCause.BrokenLink;
                }
            }
            blocker = null;
            detail = "";
            return StarvedCause.None;
        }

        /// <summary>At or below &lt;ShipFixes brokenlink&gt; (condition percent; 0: vanilla's own line, Condition 0, which cuts the grid).</summary>
        internal static bool Broken(Item item) => item.Condition <= 0f || item.ConditionPercentage <= System.Math.Max(0f, Fixes.BrokenLink.Value);

        /// <summary>
        /// A power source: no PowerTransfer, and a reactor, a battery or supercapacitor, or another powered item with a power
        /// output (a modded generator). Relays and junction boxes are not sources.
        /// </summary>
        internal static bool IsSource(Item item)
        {
            if (item?.Prefab == null) { return false; }
            if (sourcePrefabs.TryGetValue(item.Prefab, out bool source)) { return source; }
            source = item.GetComponent<PowerTransfer>() == null &&
                (item.GetComponent<Reactor>() != null || item.GetComponent<PowerContainer>() != null || (item.GetComponent<Powered>() != null && HasPowerOutput(item)));
            sourcePrefabs[item.Prefab] = source;
            return source;
        }

        /// <summary>The item has a power output connection.</summary>
        private static bool HasPowerOutput(Item item)
        {
            if (item.Connections == null) { return false; }
            foreach (var c in item.Connections)
            {
                if (c.IsPower && c.IsOutput) { return true; }
            }
            return false;
        }
    }
}
