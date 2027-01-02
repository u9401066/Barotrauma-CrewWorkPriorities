// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). Each thing of the other home place is one job (ErrandSource.CarryBack 12,
// Target the item, Rest at the old band <Tidy priority>, class Upkeep as 2.22.6's claim, 0 lives: A-7.5); a thing a bot
// carries is pinned to that bot (only it can take it out of its own pockets). As before, one run for the whole crew at a
// time and only while the station is joined and part of home, in peace. The scan (every 5 s) finds the candidates; the
// appraisal is the bot's fit and whether the sub can spare it for the walk (MaySpare, CarryBackNeedsSpare), then the walk;
// the grant builds 2.22.6's move (AIObjectiveMoveItem, DropIfFails false) through the trip table at the old priority
// (Cond.Peace), timed out after 180 s; the end judges it as 2.22.6's Update did (a board interruption is not a failure).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): carrying things back to their home place as wave-2 board jobs.</summary>
    internal static partial class Ownership
    {
        /// <summary>The board's source number of the carry-back (ErrandSource.CarryBack).</summary>
        private const int Source = (int)ErrandSource.CarryBack;
        /// <summary>The report group (the round line 雜務's 物歸原主).</summary>
        private const string Group = "物歸原主";

        /// <summary>One thing to carry back: its job and the run under way (Bot null: none).</summary>
        private sealed class Back
        {
            /// <summary>The item.</summary>
            public Item Item;
            /// <summary>The home place it goes back to.</summary>
            public HomePlace To;
            /// <summary>The bot carrying it when it was found (its entity id; 0: lying somewhere): only that bot may take it.</summary>
            public int Carrier;
            /// <summary>The selected destination and whether this bot already had the item.</summary>
            public ItemContainer Destination;
            public bool PickedUp;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public System.Func<BoardLease, string> Abort;
            /// <summary>The label (built once).</summary>
            public string Label;
            /// <summary>The bot on it now (null: none).</summary>
            public Character Bot;
            /// <summary>When the run started.</summary>
            public double Started;
            /// <summary>The run was ended by its timeout.</summary>
            public bool TimedOut;
        }

        /// <summary>The jobs made so far by item id.</summary>
        private static BoardJobs.JobCache<Back> backs => Mine.backs;
        /// <summary>The candidates of the last scan (reused).</summary>
        private static List<Back> offered => Mine.offered;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt;): the things of the other home place as board jobs while
        /// the carry-back may go on and no run is under way (one at a time). The candidates are found every
        /// <see cref="ScanInterval"/> s; a republish allocates nothing.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Config.Enabled || !Config.IsAuthority || HomeScope.Station == null) { return; }
            backs.Trim(now);
            if (!Open() || trip != null || BoardJobs.Running(Source) > 0) { return; }
            if (now >= nextScan)
            {
                nextScan = now + ScanInterval;
                Scan(now);
            }
            float priority = Tidy.Settings.Priority;
            foreach (var b in offered)
            {
                if (!Valid(b, now)) { continue; }
                b.Job.Offer = BoardJobs.ChoreOffer(b.Item.ID, Source, b.Label, "Ownership", priority, WorkClass.Upkeep, SiteOf(b.Item), pinnedTo: b.Carrier);
                BoardJobs.Publish(b.Job);
            }
        }

        /// <summary>
        /// The candidates: for each of our bots, the first thing it carries of the other place (pinned to it), then the things
        /// lying in the wrong place, at most Weights.MaxLivePerSource in all. Every 5 s.
        /// </summary>
        private static void Scan(double now)
        {
            offered.Clear();
            int max = (int)Weights.Default.MaxLivePerSource;
            Character reference = null;
            foreach (var c in Character.CharacterList)
            {
                if (offered.Count >= max) { return; }
                if (c.Removed || c.IsDead || !c.IsBot || !Config.IsManagedBot(c) || c.Inventory is not CharacterInventory) { continue; }
                reference ??= c;
                var (item, to) = CarriedForeign(c, now, spare: true, inStation: true);
                if (item != null) { offered.Add(StateOf(item, to, c.ID)); }
            }
            if (reference == null) { return; }
            foreach (var pair in HomeScope.RecordList())
            {
                if (offered.Count >= max) { return; }
                var item = pair.Key;
                var origin = pair.Value;
                if (origin == HomePlace.Away || item.Removed || Skipped(item, now) || !Lying(item, reference) || HomeScope.OuterRecord(item) != null) { continue; }
                var lying = HomeScope.PlaceOf(item.Submarine);
                // One that may not go back would hold one of the few places at every scan.
                if (lying == HomePlace.Away || lying == origin || !DockGate.May(item, origin, DrawNeed.Return, out _)) { continue; }
                offered.Add(StateOf(item, origin, 0));
            }
        }

        /// <summary>The thing still goes back: not gone, not waiting, still carried by its carrier or still lying in the other place.</summary>
        private static bool Valid(Back b, double now)
        {
            var item = b.Item;
            if (item == null || item.Removed || Skipped(item, now)) { return false; }
            if (b.Carrier != 0) { return !TakeGate.Hauled(item) && item.GetRootInventoryOwner() is Character c && c.ID == b.Carrier; }
            var lying = HomeScope.PlaceOf(item.Submarine);
            return lying != HomePlace.Away && lying != b.To && item.GetRootInventoryOwner() is not Character && DockGate.May(item, b.To, DrawNeed.Return, out _);
        }

        /// <summary>Where the item is (its room, or its container's, or its carrier's).</summary>
        private static Hull SiteOf(Item item) => item.CurrentHull ?? item.Container?.CurrentHull ?? (item.GetRootInventoryOwner() as Character)?.CurrentHull;

        /// <summary>The item's job and state (made once; the place and the carrier as last found while no run is under way).</summary>
        private static Back StateOf(Item item, HomePlace to, int carrier)
        {
            if (backs.TryGet(item.ID, out _, out var b))
            {
                if (b.Bot == null)
                {
                    b.To = to;
                    b.Carrier = carrier;
                }
                return b;
            }
            b = new Back { Item = item, To = to, Carrier = carrier, Label = $"帶回{HomeScope.PlaceName(to)}：{item.Name}" };
            var state = b;
            b.Abort = lease => AbortBack(state);
            b.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(item.ID, Source, b.Label, "Ownership", Tidy.Settings.Priority, WorkClass.Upkeep, SiteOf(item), pinnedTo: carrier),
                ClaimWhenLegacy = true,
                Appraise = (bot, offer) => Appraise(bot, state),
                ActFor = bot => ActFor(bot, state),
                Wanted = () => state.Bot != null || (Open() && Valid(state, GameClock.Now)),
                Closed = (bot, cause, why) => Closed(state, bot, cause, why),
                Group = Group,
                AtOnce = 1,
            };
            backs.Add(item.ID, b.Job, b);
            return b;
        }

        /// <summary>
        /// One bot's cell: its own carried thing only, a bot that fits, that may make the walk (the sub can spare it, or it takes
        /// nobody off the sub), and that may pick the thing up; then the walk to it.
        /// </summary>
        private static Appraisal Appraise(Character bot, Back b)
        {
            if (b.Carrier != 0 && bot.ID != b.Carrier) { return Appraisal.Blocked("只給帶著的人"); }
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (!BotFits(bot, manager)) { return Appraisal.Blocked("手上或身上不方便"); }
            if (!WalkAllowed(bot, b)) { return Appraisal.Blocked("船上抽不出人"); }
            if (b.Carrier == 0 && !Lying(b.Item, bot)) { return Appraisal.Blocked("拿不到"); }
            return BoardJobs.ChoreAppraisal(bot, SiteOf(b.Item), Weights.Default.DefaultWork, WorkClass.Upkeep, b.Item.ID);
        }

        /// <summary>The bot may walk this thing back: the sub can spare it, or the walk takes nobody off the sub (CarryBackNeedsSpare).</summary>
        private static bool WalkAllowed(Character bot, Back b) =>
            !CarryBackNeedsSpare(HomeScope.InStation(bot), b.To, b.Carrier != 0) || MaySpare(bot);

        /// <summary>
        /// The grant (or the old pick): no other run under way, the thing still going back, the bot fit and allowed, a cabinet of
        /// the place for it (<see cref="ReturnContainer"/>), then 2.22.6's move at the old priority. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, Back b)
        {
            double now = GameClock.Now;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || trip != null || b.Bot != null || !Open() || !Valid(b, now) || !BotFits(bot, manager)) { return null; }
            if ((b.Carrier != 0 && bot.ID != b.Carrier) || !WalkAllowed(bot, b)) { return null; }
            var item = b.Item;
            if (b.Carrier != 0 && (!Pockets.Accessible(bot, item) || bot.HasEquippedItem(item) ||
                CarryLedger.KeptBy(bot, item, Tidy.KeptWhy(bot), now, out _) != null)) { return null; }
            var target = ReturnContainer(bot, item, b.To);
            if (target?.GetComponent<ItemContainer>() is not ItemContainer container)
            {
                NoContainer(item, b.To, now);
                return null;
            }
            var objective = new AIObjectiveMoveItem(bot, item, manager, null, container)
            {
                // Can't put it in: the bot keeps it (never left on the floor of the wrong place again).
                DropIfFails = false,
                TakeWholeStack = false,
                Equip = false
            };
            var act = BoardJobs.Carry(bot, objective, new TripInfo(GearKind.Stow, $"帶回{item.Name}", Tidy.Settings.Priority, Cond.Peace), b.Abort);
            if (act == null) { return null; }
            // 2.22.7 recheck 3 (r3a-2): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => b.TimedOut;
            b.Bot = bot;
            b.Destination = container;
            b.PickedUp = b.Carrier != 0;
            b.Started = now;
            b.TimedOut = false;
            trip = b;
            string from = item.GetRootInventoryOwner() == bot ? "身上" : $"{Storage.HullName(item.CurrentHull)}（{HomeScope.PlaceName(HomeScope.PlaceOf(item.Submarine))}）";
            Log.Detail(LogArea.Logistics, $"[CWP 收納] 帶回原處：{bot.Name} 把{HomeScope.PlaceName(b.To)}的 {item.Name} 從{from}帶回 {target.Name} @ {Storage.HullName(target.CurrentHull)}", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Tidy, $"{item.Name}是{HomeScope.PlaceName(b.To)}的，我拿回去。", "cwpcarryback", 300f);
            return act;
        }

        /// <summary>The run's own stop: the bot no longer available, the carry-back closed (peace gone, station left), or 180 s.</summary>
        private static string AbortBack(Back b)
        {
            if (b.Bot == null) { return null; }
            if (!b.Bot.IsBot || !WorldState.IsAvailable(b.Bot)) { return "人走不開"; }
            if (!Open()) { return "不是平時了或站不在了"; }
            if (b.Item == null || b.Item.Removed || b.Destination?.Item == null || b.Destination.Item.Removed ||
                Storage.InTransit(b.Destination.Item) || !HomeScope.MayStore(b.Item, b.Destination.Item)) { return "物資已換手、另有用途或歸還地點有變"; }
            if (!Executor.Delivered(b.Item, b.Destination))
            {
                var holder = b.Item.GetRootInventoryOwner();
                if (holder == b.Bot)
                {
                    b.PickedUp = true;
                    if (Pockets.Reassigned(b.Bot, b.Item) || (b.Carrier != 0 &&
                        CarryLedger.KeptBy(b.Bot, b.Item, null, GameClock.Now, out _) != null)) { return "物資已換手、另有用途或歸還地點有變"; }
                }
                else if (b.PickedUp || holder is Character) { return "物資已換手、另有用途或歸還地點有變"; }
            }
            if (GameClock.Now - b.Started >= TripTimeout)
            {
                b.TimedOut = true;
                return $"帶回原處超過 {TripTimeout:0} 秒";
            }
            return null;
        }

        /// <summary>
        /// The run ended (leased or legacy): back in a container of its place (done); taken away for other work (no penalty,
        /// it stays on the board); else not done (2.22.6: that thing waits <see cref="SkipTime"/>).
        /// </summary>
        private static void Closed(Back b, Character bot, EndCause cause, string why)
        {
            if (b.Bot == null || bot != b.Bot) { return; }
            double now = GameClock.Now;
            b.Bot = null;
            if (trip == b) { trip = null; }
            var item = b.Item;
            if (item.Removed) { return; }
            if (Executor.Delivered(item, b.Destination) && !Storage.InTransit(b.Destination.Item) && HomeScope.PlaceOf(item.Submarine) == b.To)
            {
                returned++;
                Log.Detail(LogArea.Logistics, $"[CWP 收納] 帶回原處完成：{item.Name} → {item.Container?.Name ?? "地上"} @ {Storage.HullName(item.CurrentHull)}（{HomeScope.PlaceName(b.To)}）", Color.LightGreen);
                return;
            }
            if (!b.TimedOut && (BoardJobs.Interrupted(cause) || (item.GetRootInventoryOwner() is Character holder && holder != bot)))
            {
                Log.Detail(LogArea.Logistics, $"[CWP 收納] 帶回原處被打斷：{bot.Name} / {item.Name}（{why}）→ 之後再帶", Color.LightBlue);
                return;
            }
            failedTrips++;
            skip[item] = now + SkipTime;
            string where = item.GetRootInventoryOwner() == bot ? "還在身上" : item.ParentInventory == null ? "在地上" : $"在 {item.Container?.Name}";
            Log.Key(LogArea.Logistics, $"[CWP 收納] 帶回原處沒完成：{bot.Name} / {item.Name}（{where}；{why}）→ {SkipTime / 60:0} 分鐘後再試", Color.Orange);
        }
    }
}
