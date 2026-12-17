// 2.22.1 P3: who started each fabricator and deconstructor run (SPEC §5.6 playerMade): a run a human player started marks
// its outputs for <HomeFixes playerhold> seconds (TakeGate.PlayerMade is set to PlayerMade here); a player's "!做" order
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
        private static readonly Dictionary<Item, double> playerMade = new Dictionary<Item, double>();
        /// <summary>2.22.1: the player each of those outputs is for (who ran the machine, or whose order it was).</summary>
        private static readonly Dictionary<Item, Character> madeFor = new Dictionary<Item, Character>();
        /// <summary>Our handler on each fabricator's OnItemFabricated (removed again at the round's reset).</summary>
        private static readonly Dictionary<Fabricator, Action<Item, Character>> listening = new Dictionary<Fabricator, Action<Item, Character>>();
        /// <summary>Deconstructors a human player switched on: who, what lay in the output before, when last seen running.</summary>
        private static readonly Dictionary<Deconstructor, (Character Player, HashSet<Item> Before, double Last)> playerRuns =
            new Dictionary<Deconstructor, (Character, HashSet<Item>, double)>();
        /// <summary>The players' orders under way, by fabricator.</summary>
        private static readonly Dictionary<Fabricator, OrderRun> orders = new Dictionary<Fabricator, OrderRun>();
        /// <summary>A deconstructor run's outputs are still the player's this long after it stopped (the last items spawn a frame later).</summary>
        private const double RunTail = 5.0;
        /// <summary>A player's order marks outputs this long after its run started.</summary>
        private const double OrderFor = 600.0;
        /// <summary>Game seconds of the next look at the machines (once a second).</summary>
        private static double nextListen;

        /// <summary>
        /// The item came out of a run a human player started, or was made for a player's order, within &lt;HomeFixes
        /// playerhold&gt; seconds (TakeGate.PlayerMade; PlayerFirstRule's playerMade fact).
        /// </summary>
        internal static bool PlayerMade(Item item) =>
            item != null && playerMade.TryGetValue(item, out double at) && Timing.TotalTime - at < Fixes.PlayerHold.Value;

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
            orders[fab] = new OrderRun { Player = player, Product = product, Until = Timing.TotalTime + OrderFor };
        }

        /// <summary>A human player's character, alive.</summary>
        private static bool IsHumanPlayer(Character c) => c != null && c.IsPlayer && c.IsHuman && !c.IsDead && !c.Removed;

        /// <summary>
        /// Once a second: our handler goes on every fabricator at home that hasn't one yet (vanilla calls OnItemFabricated with
        /// the run's user for each output, Fabricator.cs:682); a deconstructor a human player switched on (its user,
        /// Deconstructor.cs:581) is watched, and what turns up in its output while it runs is that player's.
        /// </summary>
        private static void Listen(double now)
        {
            if (now < nextListen) { return; }
            nextListen = now + 1.0;
            foreach (var item in ItemScan.Of(ScanBucket.Fabricator))
            {
                if (item.GetComponent<Fabricator>() is not Fabricator fab || listening.ContainsKey(fab)) { continue; }
                Action<Item, Character> handler = (made, user) => Made(fab, made, user);
                fab.OnItemFabricated += handler;
                listening[fab] = handler;
            }
            foreach (var item in ItemScan.Of(ScanBucket.Deconstructor))
            {
                if (item.GetComponent<Deconstructor>() is not Deconstructor d || d.OutputContainer == null || !d.IsActive || !IsHumanPlayer(d.user)) { continue; }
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
            double now = Timing.TotalTime;
            if (IsHumanPlayer(user))
            {
                MarkMade(item, user, now);
                return;
            }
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

        /// <summary>Round start: our handlers come off the fabricators, the records go; TakeGate asks <see cref="PlayerMade"/>.</summary>
        private static void ResetPlayers()
        {
            foreach (var (fab, handler) in listening) { fab.OnItemFabricated -= handler; }
            listening.Clear();
            playerMade.Clear();
            madeFor.Clear();
            playerRuns.Clear();
            orders.Clear();
            nextListen = 0;
            TakeGate.PlayerMade = PlayerMade;
            TakeGate.MadeFor = MadeFor;
        }
    }
}
