// 2.22.1 P3: who started each fabricator and deconstructor run (SPEC §5.6 playerMade): a run a human player started marks
// its outputs for <HomeFixes playerhold> seconds (TakeGate.PlayerMade is set to PlayerMade when the module registers); a player's "!做" order
// marks the outputs of the run made for them the same way and is announced once.
using Barotrauma;
using Barotrauma.Items.Components;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The players' runs at the fabricators and deconstructors, and what came out of them.</summary>
    internal static partial class Fabrication
    {
        /// <summary>A player's order at a fabricator (StockTargets.TryCraftFor): for whom, what, until when it counts.</summary>
        private sealed class OrderRun
        {
            /// <summary>The player it is for.</summary>
            public Character Player;
            /// <summary>What the run makes.</summary>
            public Identifier Product;
            /// <summary>Game seconds after which the order no longer marks outputs.</summary>
            public double Until;
            /// <summary>The "做好了" line was said.</summary>
            public bool Said;
        }

        /// <summary>Outputs of a player's run (or made for a player's order), with the game second they came out.</summary>
        private static Dictionary<Item, double> playerMade => Mine.playerMade;
        /// <summary>2.22.1: the player each of those outputs is for (who ran the machine, or whose order it was).</summary>
        private static Dictionary<Item, Character> madeFor => Mine.madeFor;
        /// <summary>Our handler on each fabricator's OnItemFabricated (taken off again when the round goes: <see cref="Unhook"/>).</summary>
        private static Dictionary<Fabricator, Action<Item, Character>> listening => Mine.listening;
        /// <summary>Deconstructors a human player switched on: who, what lay in the output before, when last seen running.</summary>
        private static Dictionary<Deconstructor, (Character Player, HashSet<Item> Before, double Last)> playerRuns => Mine.playerRuns;
        /// <summary>The players' orders under way, by fabricator.</summary>
        private static Dictionary<Fabricator, OrderRun> orders => Mine.orders;
        /// <summary>A deconstructor run's outputs are still the player's this long after it stopped (the last items spawn a frame later).</summary>
        private const double RunTail = 5.0;
        /// <summary>A player's order marks outputs this long after its run started.</summary>
        private const double OrderFor = 600.0;
        /// <summary>Game seconds of the next look at the machines (once a second).</summary>
        private static ref double nextListen => ref Mine.nextListen;

        /// <summary>
        /// The item came out of a run a human player started, or was made for a player's order, within &lt;HomeFixes
        /// playerhold&gt; seconds (TakeGate.PlayerMade; PlayerFirstRule's playerMade fact).
        /// </summary>
        internal static bool PlayerMade(Item item) =>
            item != null && playerMade.TryGetValue(item, out double at) && GameClock.Now - at < Fixes.PlayerHold.Value;

        /// <summary>On a recipe part the crew put into a machine for a player (kept in the save: what he leaves there outlives the round).</summary>
        private static readonly Identifier BroughtTag = "cwpbrought".ToIdentifier();

        /// <summary>2.26.0: a delivery went into this machine's input for a player (AIObjectiveDeliver).</summary>
        internal static void NoteBrought(Item item)
        {
            if (!item.HasTag(BroughtTag)) { item.AddTag(BroughtTag); }
        }

        /// <summary>
        /// 2.26.0: nothing of a player's is in the input: it is empty, or holds only parts the crew had brought him and he went on without.
        /// Once the take gate lets them go they are materials like any other: a batch uses them, or the game puts out the one in its
        /// way. Until then three copper in the only fabricator stopped the crew's crafting there for the rest of the voyage.
        /// </summary>
        internal static bool InputFree(Fabricator fab)
        {
            foreach (var item in fab.InputContainer.Inventory.AllItems)
            {
                if (!item.HasTag(BroughtTag) || TakeGate.Judge(item) != PlayerFirstVerdict.Free) { return false; }
            }
            return true;
        }

        /// <summary>The player an output of <see cref="PlayerMade"/> is for (null: none known).</summary>
        internal static Character MadeFor(Item item) => item != null && madeFor.TryGetValue(item, out var who) ? who : null;

        /// <summary>Marks an output as made for that player now.</summary>
        private static void MarkMade(Item item, Character player, double now)
        {
            playerMade[item] = now;
            if (player != null) { madeFor[item] = player; }
        }

        /// <summary>A run for a player's order starts at the fabricator: what it makes is theirs (marked and announced once).</summary>
        internal static void Order(Fabricator fab, Character player, Identifier product)
        {
            if (fab == null || player == null) { return; }
            orders[fab] = new OrderRun { Player = player, Product = product, Until = GameClock.Now + OrderFor };
        }

        /// <summary>
        /// Once a second: our handler goes on every fabricator at home that hasn't one yet (vanilla calls OnItemFabricated with
        /// the run's user for each output, Fabricator.cs:682); a deconstructor a human player switched on (its user,
        /// Deconstructor.cs:581) is watched, and what turns up in its output while it runs is that player's.
        /// </summary>
        private static void Listen(double now)
        {
            if (!Cadence.Due(ref nextListen, now, 1.0)) { return; }
            foreach (var item in ItemScan.Of(ScanBucket.Fabricator))
            {
                if (item.GetComponent<Fabricator>() is not Fabricator fab || listening.ContainsKey(fab)) { continue; }
                Action<Item, Character> handler = (made, user) => Made(fab, made, user);
                fab.OnItemFabricated += handler;
                listening[fab] = handler;
            }
            foreach (var item in ItemScan.Of(ScanBucket.Deconstructor))
            {
                if (item.GetComponent<Deconstructor>() is not Deconstructor d || d.OutputContainer == null || !d.IsActive || !Players.Is(d.user)) { continue; }
                if (playerRuns.TryGetValue(d, out var run) && run.Player == d.user) { playerRuns[d] = (run.Player, run.Before, now); }
                else { playerRuns[d] = (d.user, new HashSet<Item>(d.OutputContainer.Inventory.AllItems), now); }
            }
            foreach (var (d, run) in playerRuns.ToList())
            {
                if (d.Item.Removed || now - run.Last > RunTail)
                {
                    playerRuns.Remove(d);
                    continue;
                }
                foreach (var output in d.OutputContainer.Inventory.AllItems)
                {
                    if (run.Before.Add(output)) { MarkMade(output, run.Player, now); }
                }
            }
            if (playerMade.Count > 256)
            {
                foreach (var old in playerMade.Where(p => p.Key.Removed || now - p.Value >= Fixes.PlayerHold.Value).Select(p => p.Key).ToList())
                {
                    playerMade.Remove(old);
                    madeFor.Remove(old);
                }
            }
            foreach (var fab in orders.Where(o => now > o.Value.Until || o.Key.Item.Removed).Select(o => o.Key).ToList()) { orders.Remove(fab); }
        }

        /// <summary>
        /// One output of a fabricator run: a human player's run marks it as theirs; a run made for a player's order marks it for
        /// them and says once that it is ready.
        /// </summary>
        private static void Made(Fabricator fab, Item item, Character user)
        {
            if (item == null) { return; }
            double now = GameClock.Now;
            if (Players.Is(user))
            {
                MarkMade(item, user, now);
                return;
            }
            if (StockTargets.CrewMade(fab, item, user)) { return; }
            if (!orders.TryGetValue(fab, out var order) || now > order.Until || item.Prefab.Identifier != order.Product) { return; }
            MarkMade(item, order.Player, now);
            // SPEC §5.4: the made item is brought to the player as a request (nothing while the board doesn't take it).
            PlayerRequests.OrderMade(order.Player, item);
            if (order.Said || user == null) { return; }
            order.Said = true;
            Journal.Note("庫存", $"{user.Name} 幫 {order.Player.Name} 做好 {item.Name}，放在 {fab.Item.Name}");
            Speech.Say(user, Talk.Chatter, Topic.Work, Lines.Get("stock.ready", "[player]，你要的[item]做好了，在[machine]。",
                ("player", order.Player.Name), ("item", item.Name), ("machine", fab.Item.Name)), "cwpstockready", 10f);
        }

        /// <summary>The last round goes, or CWP is unloaded: our handlers come off the fabricators.</summary>
        private static void Unhook()
        {
            foreach (var (fab, handler) in listening) { fab.OnItemFabricated -= handler; }
        }
    }
}
