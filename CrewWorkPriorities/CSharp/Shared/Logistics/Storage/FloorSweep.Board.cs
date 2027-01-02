// contract 2.22.7 C0 (SPEC-2.22.7 §3.7, BoardJobs wave 2); body K2. App/BoardKinds.Logistics calls Publish once a second as a
// board-job source (its own try and perf slot). Each due item (the 4 s floor scan, FloorSweep.Update) is one job
// (ErrandSource.FloorSweep 35, Target the item, Rest at the old band <FloorSweep priority> (35), class Chore, 0 lives:
// A-7.5); at most MaxJobs (3) sweepers at a time as before (no new job while three run; a grant past it is let go). The
// appraisal is the bot's fit (hands, pockets, aboard, no gear-keeping order) and the walk to the item; the grant builds the
// same move as 2.22.6 (AIObjectiveMoveItem with DropIfFails false)
// through the trip table at the old priority (Cond.Peace), timed out after 120 s; the end (FloorSweep.Trips.cs) judges it as
// 2.22.6's Settle did. The item and kind waits (a kind with no cabinet at a place, an item that keeps failing, a kind that
// keeps failing) are facts about the items, kept as eligibility; a bot's own failed run is the failure memory's (the
// actuator notes it; a "nowhere to put it" grant notes NoPlace for that bot with the old 180 s).
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>2.22.7 (K2): the floor sweep as wave-2 board jobs.</summary>
    internal static partial class FloorSweep
    {
        /// <summary>The board's source number of the sweep (ErrandSource.FloorSweep).</summary>
        private const int Source = (int)ErrandSource.FloorSweep;
        /// <summary>The report group (the round line 雜務's 掃地).</summary>
        private const string Group = "掃地";

        /// <summary>One due item's job and the run under way (Bot null: none).</summary>
        private sealed class Sweep
        {
            /// <summary>The item.</summary>
            public Item Item;
            /// <summary>Its board job (built once).</summary>
            public BoardJob Job;
            /// <summary>The run's abort rule (built once).</summary>
            public System.Func<BoardLease, string> Abort;
            /// <summary>The label (built once).</summary>
            public string Label;
            /// <summary>The bot on it now (null: none).</summary>
            public Character Bot;
            /// <summary>The duffel bag it was in (null: the floor).</summary>
            public Item Bag;
            /// <summary>The cabinet it goes to.</summary>
            public Item Target;
            /// <summary>One candidate (including none) shared by bidders for this floor item.</summary>
            public Item Preview;
            /// <summary>When to try a fresh home search; the actual slot is rechecked for each bid.</summary>
            public double ProbeAfter;
            /// <summary>Give a different key holder first try next scan after a personal miss.</summary>
            public Character Missed;
            /// <summary>The run's objective.</summary>
            public AIObjective Objective;
            /// <summary>When the run started.</summary>
            public double Started;
            /// <summary>Where it lay, in words.</summary>
            public string From;
            /// <summary>The run was ended by its timeout (a failure, not an interruption).</summary>
            public bool TimedOut;
            /// <summary>FIXPLAN-1218 S7-1: how far the cabinet was from the item when the run started (pixels).</summary>
            public float StartGap;
            /// <summary>2.26.0: since when the bot has had the thing in hand (seen once a second; NaN: not yet).</summary>
            public double HeldSince;
        }

        /// <summary>The jobs made so far by item id.</summary>
        private static BoardJobs.JobCache<Sweep> sweeps => Mine.sweeps;

        /// <summary>
        /// Once a second (BoardJobs.Sources, &lt;BoardFixes jobswave2&gt; and &lt;FloorSweep enabled&gt;): the due items as board
        /// jobs while the sweep may go on, none new while <see cref="MaxJobs"/> runs are under way (the per-source cap keeps
        /// at most Weights.MaxLivePerSource live). No allocation once an item's job exists.
        /// </summary>
        internal static void Publish(double now)
        {
            if (!BoardJobs.Wave2 || !Settings.Enabled || !Config.Enabled || !Config.IsAuthority || due.Count == 0) { return; }
            sweeps.Trim(now);
            if (!ShipMode.Gate(ShipGate.Chores) || BoardJobs.Running(Source) >= MaxJobs) { return; }
            bool looked = false;
            foreach (var item in due)
            {
                if (!Eligible(item, now)) { continue; }
                if (!looked)
                {
                    looked = true;
                    FillCarried();
                }
                // 2.23.1: not while somebody else is putting it away.
                if (carriedNow.ContainsKey(item) || !Storage.AnyoneMayPut(item, now)) { continue; }
                var s = StateOf(item);
                var hull = item.CurrentHull ?? item.Container?.CurrentHull;
                s.Job.Offer = BoardJobs.ChoreOffer(item.ID, Source, s.Label, "FloorSweep", Settings.Priority, WorkClass.Chore, hull);
                BoardJobs.Publish(s.Job);
            }
        }

        /// <summary>What some bot is putting away now, and who (<see cref="FillCarried"/>; reused).</summary>
        private static Dictionary<Item, Character> carriedNow => Mine.carriedNow;

        /// <summary>
        /// What some bot is putting away now: a move or tidying trip on its list, and the attempt it is on. Not what vanilla's
        /// cleanup merely has on its list: the loop keeps an objective for every target it knows (Ref AIObjectiveLoop
        /// CreateObjectives), so until 2.23.0 one bot's list made every loose item "already carried" and the sweep's grants
        /// for them came to nothing.
        /// </summary>
        private static void FillCarried()
        {
            carriedNow.Clear();
            carriedAt = GameClock.Now;
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || c.AIController is not HumanAIController ai) { continue; }
                foreach (var o in ai.ObjectiveManager.Objectives) { AddCarried(o, c); }
                for (var o = ai.ObjectiveManager.CurrentObjective; o != null; o = o.CurrentSubObjective) { AddCarried(o, c); }
            }
        }

        /// <summary>The item this one objective of the bot's puts away, if it is one that does (two bots on one thing: the first counts).</summary>
        private static void AddCarried(AIObjective o, Character bot)
        {
            if (o is AIObjectiveCleanupItem cleanup && cleanup.item != null) { carriedNow.TryAdd(cleanup.item, bot); }
            else if (o is AIObjectiveMoveItem move && move.TargetItem != null) { carriedNow.TryAdd(move.TargetItem, bot); }
        }

        /// <summary>The board key of an item's sweep.</summary>
        private static WorkKey KeyOf(Item item) => new WorkKey(WorkKind.Job, item.ID, Source);

        internal static bool Moving(Item item) => BoardJobs.Busy(KeyOf(item)) || ClearOf(item) != null;

        /// <summary>The item's job and state (made once).</summary>
        private static Sweep StateOf(Item item)
        {
            if (sweeps.TryGet(item.ID, out _, out var s)) { return s; }
            s = new Sweep { Item = item, Label = $"掃地：{item.Name}" };
            var state = s;
            s.Abort = lease => AbortSweep(state);
            s.Job = new BoardJob
            {
                Offer = BoardJobs.ChoreOffer(item.ID, Source, s.Label, "FloorSweep", Settings.Priority, WorkClass.Chore, item.CurrentHull),
                Appraise = (bot, offer) => Appraise(bot, state),
                Can = bot => Storage.MayPut(bot, state.Item, GameClock.Now),
                ActFor = bot => ActFor(bot, state),
                Wanted = () => Settings.Enabled && (state.Bot != null || (ShipMode.Gate(ShipGate.Chores) && Eligible(state.Item, GameClock.Now))),
                Closed = (bot, cause, why) => Closed(state, bot, cause, why),
                Group = Group,
                AtOnce = MaxJobs,
            };
            sweeps.Add(item.ID, s.Job, s);
            return s;
        }

        /// <summary>One bot's cell: it fits (hands, pockets, aboard), can carry the item, and walks to it.</summary>
        private static Appraisal Appraise(Character bot, Sweep s)
        {
            var manager = (bot.AIController as HumanAIController)?.ObjectiveManager;
            if (!BotFits(bot, manager, out var inv)) { return Appraisal.Blocked("手上或身上不方便"); }
            if (!CanCarry(bot, inv, s.Item)) { return Appraisal.Blocked("身上放不下"); }
            if (s.Bot != bot && !Storage.MayPut(bot, s.Item, GameClock.Now)) { return Appraisal.Blocked("打不開能放它的櫃子"); }
            var hull = s.Item.CurrentHull ?? s.Item.Container?.CurrentHull;
            if (s.Bot == null && !BidPlace(bot, s, hull, GameClock.Now)) { return Appraisal.Blocked("沒有地方放"); }
            return BoardJobs.ChoreAppraisal(bot, hull, Weights.Default.DefaultWork, WorkClass.Chore, s.Item.ID);
        }

        /// <summary>
        /// MayPut only remembers openers by kind. Probe once per floor scan, not once per bot, and never
        /// promise space on a bid. A grant still runs PlaceFor for the winner's own home and current rules.
        /// </summary>
        private static bool BidPlace(Character bot, Sweep s, Hull hull, double now)
        {
            if (!Storage.Settings.Enabled) { return false; }
            if (now >= s.ProbeAfter)
            {
                if (s.Missed == bot && now < s.ProbeAfter + 1.1) { return false; }
                s.ProbeAfter = now + ScanInterval;
                s.Preview = Storage.ContainerFor(bot, s.Item);
                // A lock or a failed route can be personal. Never record a failed trip for an unawarded bid.
                s.Missed = s.Preview == null && !Storage.RoomPromised(s.Item) && !Storage.KnownNoPlace(s.Item) ? bot : null;
            }
            return SlotReady(bot, s.Item, hull, s.Preview);
        }

        /// <summary>A live slot, including cargo exclusions and incoming trips, on a reachable second leg.</summary>
        private static bool SlotReady(Character bot, Item item, Hull from, Item target)
        {
            if (target == null || target.Removed || target == item.Container || target.CurrentHull == null) { return false; }
            bool open = !Storage.Unreachable(bot, target) && target.IsInteractable(bot) && target.HasAccess(bot);
            return CanBidSlot(open, open && Storage.HasPlace(target.GetComponent<ItemContainer>(), item, bot),
                HullChart.Seconds(from, target.CurrentHull));
        }

        /// <summary>A cached opener alone cannot qualify a trip.</summary>
        internal static bool CanBidSlot(bool open, bool unclaimed, float seconds) =>
            open && unclaimed && seconds >= 0f && seconds < float.PositiveInfinity;

        /// <summary>
        /// The grant (or the old pick): the item still due and not being carried, fewer than <see cref="MaxJobs"/> other
        /// sweepers, a cabinet for it (<see cref="PlaceFor"/>), then 2.22.6's move at the old priority. Null: not now.
        /// </summary>
        private static Actuation ActFor(Character bot, Sweep s)
        {
            double now = GameClock.Now;
            var item = s.Item;
            var manager = (bot?.AIController as HumanAIController)?.ObjectiveManager;
            if (manager == null || s.Bot != null || !ShipMode.Gate(ShipGate.Chores) || !Eligible(item, now) || !BotFits(bot, manager, out var inv)) { return null; }
            int others = BoardJobs.Running(Source) - (BoardJobs.RunningFor(bot, Source) == s.Job ? 1 : 0);
            if (others >= MaxJobs || !CanCarry(bot, inv, item) || Carried(item)) { return null; }
            var target = PlaceFor(bot, item, now);
            if (target == null)
            {
                if (!Storage.RoomPromised(item)) { FailMemory.Note(bot, KeyOf(item), EndCause.NoPlace, now, "沒有地方放", (float)FailBackoff); }
                return null;
            }
            if (!SlotReady(bot, item, item.CurrentHull ?? item.Container?.CurrentHull, target)) { return null; }
            var bag = item.ParentInventory != null ? item.Container : null;
            // A move of our own, like reshelving: picks it up (into the hands if it only goes there) and puts it in.
            var objective = new AIObjectiveMoveItem(bot, item, manager, null, target.GetComponent<ItemContainer>())
            {
                TakeWholeStack = true,
                DropIfFails = false,
                Equip = false
            };
            var act = BoardJobs.Carry(bot, objective, new TripInfo(GearKind.Stow, $"收{item.Name}", Settings.Priority, Cond.Peace), s.Abort);
            if (act == null) { return null; }
            // 2.22.7 recheck 3 (r3a-2): only its own time limit is a failure; its other stops are the bot called away.
            act.AbortTimedOut = lease => s.TimedOut;
            s.Bot = bot;
            s.Bag = bag;
            s.Target = target;
            s.Objective = objective;
            s.Started = now;
            s.TimedOut = false;
            s.HeldSince = double.NaN;
            s.StartGap = Vector2.Distance(item.WorldPosition, target.WorldPosition);
            s.From = bag != null ? $"{bag.Name}裡" : $"地上（{Storage.HullName(item.CurrentHull)}）";
            Log.Detail(LogArea.Board, $"[CWP 雜務] 掃地 {bot.Name}（0 條命，雜務 {Settings.Priority:0} 點）：{s.From}的 {item.Name} → {target.Name} @ {Storage.HullName(target.CurrentHull)}", Color.LightBlue);
            Speech.Say(bot, Talk.Chatter, Topic.Tidy, bag != null ? $"把{bag.Name}裡的{item.Name}收好。" : $"地上有{item.Name}，我收起來。", "cwpfloor", 300f);
            return act;
        }

        /// <summary>The run's own stop: the bot no longer free (called away), the peace gone, its place gone (2.26.0), or 120 s (a timeout: a failure).</summary>
        private static string AbortSweep(Sweep s)
        {
            if (s.Bot == null) { return null; }
            if (double.IsNaN(s.HeldSince) && s.Item.GetRootInventoryOwner() == s.Bot) { s.HeldSince = GameClock.Now; }
            if (!s.Bot.IsBot || !WorldState.IsAvailable(s.Bot)) { return "人走不開"; }
            if (!ShipMode.Gate(ShipGate.Chores)) { return "不是平時了"; }
            if (Storage.LostPlace(s.Target, s.Item, s.Bot) is string lost) { return lost; }
            if (GameClock.Now - s.Started >= JobTimeout)
            {
                s.TimedOut = true;
                return $"{JobTimeout:0} 秒還沒做完";
            }
            return null;
        }

        /// <summary>The bot can sweep: aboard our sub with free hands, an inventory, and no order that keeps its gear on.</summary>
        private static bool BotFits(Character character, AIObjectiveManager manager, out CharacterInventory inv)
        {
            inv = character?.Inventory as CharacterInventory;
            if (inv == null || manager == null || character.CurrentHull == null || !WorldState.IsCrewSub(character.Submarine)) { return false; }
            return !character.LockHands && !DivingGear.OrderKeepsGear(manager);
        }

        /// <summary>
        /// A due item may be swept now: not gone, not waiting (its own failures, its kind's, no cabinet for its kind here), and
        /// still on the floor or still in a duffel bag that is on the floor (the list is a few seconds old). No allocation.
        /// </summary>
        private static bool Eligible(Item item, double now)
        {
            if (item == null || item.Removed || (skip.TryGetValue(item, out var s) && now < s.Until)) { return false; }
            // 2.22.7 review (jobs-4): a unit the stock ledger moves is the ledger's (never two bots after one item).
            if (StockLedger.MoveLive(item) || Storage.UsingCrate(item)) { return false; }
            if (!Storage.MayOffer(item, now, out _, put: false)) { return false; }
            if (prefabFails.TryGetValue(item.Prefab, out var pf) && now < pf.Until) { return false; }
            bool inBag = item.ParentInventory != null;
            if (inBag && !(item.Container is Item holder && holder.HasTag(DespawnContainer) && holder.ParentInventory == null)) { return false; }
            // FIXPLAN-1218 S7-1: the shared memory first (noplace on: the sweep keeps no kind wait of its own).
            if (Storage.KnownNoPlace(item)) { return false; }
            return !(noPlace.TryGetValue((item.Prefab, HomeScope.PlaceOf(item.Submarine)), out double waitUntil) && now < waitUntil);
        }

        /// <summary>
        /// The cabinet the item goes to for this bot (Storage.ContainerFor); none: the kind waits at this place (no cabinet for
        /// it) or the item waits (nowhere else to put it), as the old pick did. Null: not now. 2.26.0: every place spoken for by what
        /// others bring: this item waits a moment, no more (<see cref="Storage.RoomPromised"/>).
        /// </summary>
        private static Item PlaceFor(Character character, Item item, double now)
        {
            var place = HomeScope.PlaceOf(item.Submarine);
            var container = Storage.ContainerFor(character, item);
            if (container == null && Storage.RoomPromised(item))
            {
                noRoom.Remove(item);
                skip[item] = (now + Storage.PromisedWait, skip.TryGetValue(item, out var before) ? before.Failures : 0);
                return null;
            }
            if (container == null) { noRoom.Add(item); } else { noRoom.Remove(item); }
            if (container == null)
            {
                if (Storage.NoPlaceOn)
                {
                    // FIXPLAN-1218 S7-1, S7-5: the shared memory holds the kind (when the cause is the place's); this bot's own
                    // cause (locked, no way) is its failure memory (ActFor). The line once per kind and round (B6).
                    bool known = Storage.KnownNoPlace(item);
                    Storage.NoteNoPlace($"[CWP 地板] 沒有地方收 {item.Name}（{Storage.HomeReason(item)}）→ " +
                        (known ? "大家先不收這種東西，直到有地方放" : $"{character.Name} 先不收它"), item);
                    // 2.22.7 review 2 (r2b-1): the old pick (<BoardFixes jobswave2> off) has no failure memory of its own, so
                    // an item the memory doesn't hold waits as the old path's did (no HomeFor search for it every pass).
                    if (!known && !BoardJobs.Wave2) { skip[item] = (now + FailBackoff, skip.TryGetValue(item, out var w) ? w.Failures + 1 : 1); }
                    return null;
                }
                // No cabinet for this kind at this place: the kind waits, not item by item.
                noPlace[(item.Prefab, place)] = now + FailBackoff;
                // S7-5 (<StockFixes storage>, B6): printed once per kind and round, then the journal; storage off: every time.
                Storage.NoteNoPlace($"[CWP 地板] 沒有地方收 {item.Name}（{Storage.HomeReason(item)}）→ {FailBackoff / 60:0} 分鐘內{HomeScope.PlaceName(place)}的這種東西先不收", item);
                return null;
            }
            if (container == item.Container)
            {
                skip[item] = (now + FailBackoff, skip.TryGetValue(item, out var f) ? f.Failures + 1 : 1);
                return null;
            }
            return container;
        }
    }
}
