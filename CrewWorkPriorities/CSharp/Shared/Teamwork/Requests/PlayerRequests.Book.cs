// 2.22.1 P2 (player requests): the request book. A request (one player's "!拿 鋼 5", or the missing ingredients of a recipe)
// has parts (one per item kind), and each part is carried in loads (one Deliver job each: what one bot carries in one trip).
using Barotrauma;
using Barotrauma.Networking;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The book of this round's requests: open ones being delivered, closed ones kept for the I11 monitor.</summary>
    internal static partial class PlayerRequests
    {
        /// <summary>Loads per request at most (a Deliver key's target is serial × 8 + the load's index).</summary>
        private const int LoadSlots = 8;
        /// <summary>Requests kept in the book (closed ones beyond this are forgotten, oldest first).</summary>
        private const int BookMax = 200;

        /// <summary>One player's request.</summary>
        private sealed class Request
        {
            /// <summary>1, 2, … this round.</summary>
            public int Serial;
            /// <summary>The player it is for.</summary>
            public Character Player;
            /// <summary>The player's client (null: the host's console, single player).</summary>
            public Client Client;
            /// <summary>Deliver (asked by name) or FabHelp (a recipe's missing ingredients).</summary>
            public HomeTask Task = HomeTask.Deliver;
            /// <summary>The bot the player named (null: whoever is best placed; the board decides either way).</summary>
            public Character Named;
            /// <summary>Game seconds it was asked.</summary>
            public double AskedAt;
            /// <summary>Game seconds of the first answer to the player (NaN: none yet).</summary>
            public double RepliedAt = double.NaN;
            /// <summary>The player withdrew this request at this time. A withdrawal is not an answer.</summary>
            public double WithdrawnAt = double.NaN;
            /// <summary>A reason was said (busy, scarce, nothing there, board off): I11's "reasoned refusal".</summary>
            public bool Reasoned;
            /// <summary>A bot has held one of its leases.</summary>
            public bool EverHeld;
            /// <summary>Done one way or the other.</summary>
            public bool Closed;
            /// <summary>How it ended ("送到了", "取消", …).</summary>
            public string Outcome = "";
            /// <summary>FabHelp: the fabricator its ingredients go into while it is idle (null: the player's inventory).</summary>
            public Item Fabricator;
            /// <summary>The player waited at a fabricator when asking (the value's half again).</summary>
            public bool AtFabricator;
            /// <summary>The kinds of item asked for.</summary>
            public readonly List<Part> Parts = new List<Part>();
            /// <summary>The busy line ("大家都在忙更急的事") was said.</summary>
            public bool BusySaid;
            /// <summary>The waiting acknowledgement was sent.</summary>
            public bool AckSaid;
            /// <summary>The grant line was said (once per request).</summary>
            public bool GrantSaid;
            /// <summary>The take dips into a reserve (said with the grant).</summary>
            public bool Dips;
            /// <summary>Automatic fabricator help: the recipe the player was looking at (null: asked in chat); it ends when they move on.</summary>
            public FabricationRecipe AutoRecipe;
            /// <summary>2.22.1: a "!做" order's output being brought (its outputs are added as they come out; null: asked by name).</summary>
            public ItemPrefab Order;

            /// <summary>What it asks for, in words, for the journal ("鋼 ×5", "鋼 ×2、銅 ×1").</summary>
            public string Words => string.Join("、", Parts.Select(p => $"{p.Name} ×{p.Want}"));
            /// <summary>The same for a line that is said: what is brought, never "×0" of what nobody found.</summary>
            public string Spoken => Listed(Parts.Select(p => (p.Name, p.Want))).Said;
        }

        /// <summary>One kind of item in a request.</summary>
        private sealed class Part
        {
            /// <summary>The item.</summary>
            public ItemPrefab Prefab;
            /// <summary>Its name in the server's language.</summary>
            public string Name = "";
            /// <summary>How many are wanted.</summary>
            public int Want;
            /// <summary>How many arrived (or the player already had).</summary>
            public int Delivered;
            /// <summary>A recipe's part: how many of them could be brought when its recipe was looked at (<see cref="Lacks"/>).</summary>
            public int Found;
            /// <summary>The stack is good enough (a recipe's condition range; null: any, the fuller first).</summary>
            public Func<Item, bool> Fits;
            /// <summary>The stacks a load didn't get: not planned again.</summary>
            public readonly HashSet<Item> Skip = new HashSet<Item>();
            /// <summary>The stack is one to bring.</summary>
            public bool Takes(Item item) => !Skip.Contains(item) && (Fits == null || Fits(item));
            /// <summary>No more source for it: no new loads.</summary>
            public bool Exhausted;
            /// <summary>Times a lost load was planned again (once at most).</summary>
            public int Replans;
        }

        /// <summary>One trip: the stacks one bot carries, and its Deliver job.</summary>
        private sealed class Load
        {
            /// <summary>The request.</summary>
            public Request Request;
            /// <summary>The part it carries.</summary>
            public Part Part;
            /// <summary>Its slot (0..7): the key's target is serial × 8 + this.</summary>
            public int Index;
            /// <summary>The board's key.</summary>
            public WorkKey Key;
            /// <summary>The reserved stacks.</summary>
            public readonly List<Item> Items = new List<Item>();
            /// <summary>The job offered for it.</summary>
            public HomeJob Job;
            /// <summary>The bot carrying it (null: not granted).</summary>
            public Character Bot;
            /// <summary>The bot's objective.</summary>
            public AIObjectiveDeliver Objective;
            /// <summary>Done (delivered, lost, cancelled).</summary>
            public bool Finished;
            /// <summary>Takes both hands (one suit, one crate).</summary>
            public bool BothHands;
            /// <summary>The load's place for the station gate.</summary>
            public HomePlace Place = HomePlace.Sub;

            /// <summary>How many stacks it carries.</summary>
            public int Count => Items.Count;
        }

        /// <summary>This round's requests, oldest first.</summary>
        private static List<Request> book => Mine.book;
        /// <summary>The loads not finished yet.</summary>
        private static List<Load> loads => Mine.loads;
        /// <summary>The last serial given this round.</summary>
        private static ref int serial => ref Mine.serial;

        /// <summary>Only a live load owned by this request book may join the request, even when slots are reused.</summary>
        internal static GoalLink GoalFor(WorkKey key)
        {
            if (key.Kind != WorkKind.Deliver || key.Target < LoadSlots) { return default; }
            foreach (var load in loads)
            {
                if (load.Finished || !load.Key.Equals(key) || load.Request is not Request r || r.Closed) { continue; }
                return DeliveryGoal(key, r.Serial, r.Task);
            }
            return default;
        }

        internal static GoalLink DeliveryGoal(WorkKey key, int request, HomeTask task) =>
            request > 0 && key.Kind == WorkKind.Deliver && key.Target / LoadSlots == request &&
            key.Sub == (int)task && task is HomeTask.Deliver or HomeTask.FabHelp
                ? new GoalLink(GoalKind.Request, request, task == HomeTask.FabHelp ? "製造補料" : "送貨")
                : default;

        /// <summary>The open requests (asked, not yet delivered or given up), for the backlog and the docked summary.</summary>
        public static int Open
        {
            get
            {
                int n = 0;
                foreach (var r in book) { if (!r.Closed) { n++; } }
                return n;
            }
        }

        /// <summary>"鐵 ×9、塑膠": each kind once, "×n" from two on, none that isn't there.</summary>
        private static Worded Listed(IEnumerable<(string Name, int Count)> kinds) =>
            Worded.Join("、", ", ", kinds.Where(k => k.Count > 0).GroupBy(k => k.Name).Select(g => (Name: g.Key, Count: g.Sum(k => k.Count)))
                .Select(k => (Worded)(k.Count > 1 ? $"{k.Name} ×{k.Count}" : k.Name)));

        /// <summary>A new request in the book (the oldest closed one goes when the book is full).</summary>
        private static Request NewRequest(Character player, Client client, HomeTask task, Character named, double now)
        {
            if (book.Count >= BookMax && book.FindIndex(r => r.Closed) is int old && old >= 0) { book.RemoveAt(old); }
            var r = new Request { Serial = ++serial, Player = player, Client = client, Task = task, Named = named, AskedAt = now, AtFabricator = AtFabricator(player) != null };
            book.Add(r);
            return r;
        }

        /// <summary>The live loads of a request.</summary>
        private static IEnumerable<Load> LoadsOf(Request r) => loads.Where(l => l.Request == r && !l.Finished);

        /// <summary>A free load slot of the request (-1: all eight in use).</summary>
        private static int FreeSlot(Request r)
        {
            for (int i = 0; i < LoadSlots; i++)
            {
                if (!loads.Any(l => l.Request == r && l.Index == i && !l.Finished)) { return i; }
            }
            return -1;
        }

        /// <summary>Closes a request: its loads are withdrawn and stopped (a carried stack goes home with the ledger's tidying).</summary>
        private static void Close(Request r, string outcome)
        {
            if (r.Closed) { return; }
            r.Closed = true;
            r.Outcome = outcome ?? "";
            foreach (var load in LoadsOf(r).ToList()) { EndLoad(load, outcome); }
            Journal.Note(Tag, $"#{r.Serial} {r.Player?.Name}：{r.Words} → {r.Outcome}");
        }

        /// <summary>
        /// Closes what the player himself gave up (he moved on, or cancelled it), and its lines still waiting for their turn aren't
        /// said (2.26.0, F3): "I'll get the batteries" seven seconds later helps nobody. Not in <see cref="Close"/>: what ends a
        /// request by itself ("nothing here", "waited too long") is queued a moment before and has to be said.
        /// </summary>
        private static void Drop(Request r, string outcome)
        {
            if (r.Closed) { return; }
            r.WithdrawnAt = GameClock.Now;
            Close(r, outcome);
            Speech.Unsay($"cwp.request.{r.Serial}");
        }

        /// <summary>A load carried this long (s) with everything in hand should have been handed over: said in red when it ends so.</summary>
        private const double HeldTooLong = 60.0;

        /// <summary>Ends one load: withdrawn from the board and its objective stopped (what it still holds is noted first).</summary>
        private static void EndLoad(Load load, string why)
        {
            if (load.Finished) { return; }
            if (load.Objective is AIObjectiveDeliver run && !run.Finished && run.Holding > 0)
            {
                string who = load.Bot?.Name, item = load.Part.Name;
                if (run.HeldFor < HeldTooLong) { Journal.Note(Tag, $"#{load.Request.Serial} {who} 還拿著 {item} ×{run.Holding}（拿到 {run.HeldFor:0} 秒），先收回去"); }
                else { Log.Problem(LogArea.Home, $"[CWP 玩家要求] #{load.Request.Serial} {who} 還拿著 {item} ×{run.Holding}（拿到 {run.HeldFor:0} 秒），一直沒交出去，先收回去"); }
            }
            load.Finished = true;
            load.Objective?.Stop(why);
            HomeJobs.Withdraw(load.Key, why);
            loads.Remove(load);
        }

        /// <summary>The stacks reserved by live loads (never planned twice).</summary>
        private static bool Reserved(Item item)
        {
            foreach (var load in loads)
            {
                if (!load.Finished && load.Items.Contains(item)) { return true; }
            }
            return false;
        }

        /// <summary>The player's live request whose load a bot holds (I12: the gate's forPlayer for that bot's pick-ups).</summary>
        private static Character DeliveringFor(Character bot)
        {
            foreach (var load in loads)
            {
                if (!load.Finished && load.Bot == bot) { return load.Request.Player; }
            }
            return null;
        }

        /// <summary>The player is still someone to bring things to: alive, connected, on our team.</summary>
        private static bool Here(Character player) =>
            Players.Present(player) && Sides.IsCrew(player);
    }
}
