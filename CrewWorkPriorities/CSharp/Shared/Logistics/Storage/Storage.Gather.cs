using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gathering scattered stock (2.20.7, &lt;Storage gather&gt;): in peace idle bots move one stack at a time toward where
    /// <see cref="HomeFor"/> would put it now, with hysteresis so that nothing is carried back and forth: only to the main
    /// cabinet, to the item's own labelled cabinet, onto a bigger stack of the same item in its zone, or out of another
    /// zone (or a crate) into its own zone; never between two overflow cabinets, and an item moved stays put for a while.
    /// 2.26.1: never out of the place the game names as its own (<see cref="InOwnPlace"/>), nor from cabinet to cabinet of a room.
    /// Also the end of every move (refill, rotation, gathering): done, called away, or not done and why.
    /// </summary>
    internal static partial class Storage
    {
        /// <summary>Stacks looked at per scan (the cabinets are taken in turns), so a scan stays cheap on a big sub.</summary>
        private const int GatherBudget = 40;
        /// <summary>A stack gathered once stays where it went this long (seconds).</summary>
        private const double GatherHold = 600.0;
        /// <summary>Called away: not moved again for this long (seconds), then tried again.</summary>
        private const double InterruptHold = 60.0;
        /// <summary>Within this of the cabinet (pixels) a bot that still holds the item was there and couldn't put it in.</summary>
        private const float AtCabinet = 250f;
        private static ref int gatherCursor => ref Lasting.gatherCursor;

        /// <summary>The spread look's name: the module's, whose slot its time counts in.</summary>
        private const string GatherJob = "分區收納";
        /// <summary>Stacks looked at between two looks at the job's clock.</summary>
        private const int GatherSlice = 4;
        /// <summary>A look that takes longer than this (s) is counted stale.</summary>
        private const double GatherFresh = 5.0;

        /// <summary>What a gathering look found.</summary>
        private sealed class GatherFind
        {
            /// <summary>The best move so far (null: none).</summary>
            public Move Best;
            /// <summary>The look went through to its end (false: the bot left or the cabinets' map was made anew meanwhile).</summary>
            public bool Whole;
        }

        /// <summary>
        /// <see cref="FindMisplaced"/> for the board: a refill is wanted at once; else the gathering look starts, spread over frames
        /// (2.26.0: probably what made most of the restock pass's longest calls, <see cref="Look"/>'s file). What it finds is wanted
        /// when it ends, some frames later than before; who carries it is the board's. False: this bot carries nothing itself.
        /// </summary>
        private static bool LookForBoard(Character character, double now)
        {
            var refill = FindRefill(character, now);
            lastFound = refill == null ? 0 : 1;
            if (refill != null) { Want(refill, now); }
            else if (Settings.Gather && !Spread.Running(GatherJob)) { Spread.Add(GatherJob, () => GatherPass(character), 0f, GatherFresh); }
            return false;
        }

        /// <summary>The finished spread look (null: none, or taken already).</summary>
        private static ref GatherFind gathering => ref Mine.gathering;

        /// <summary>The spread look: its steps, then what it found is left for <see cref="TakeGather"/>.</summary>
        private static IEnumerator GatherPass(Character character)
        {
            var find = new GatherFind();
            foreach (var _ in GatherSteps(character, find)) { yield return null; }
            gathering = find;
        }

        /// <summary>The module's next beat after a spread look: its move is wanted if it can still be made.</summary>
        private static void TakeGather(double now)
        {
            if (gathering is not GatherFind find) { return; }
            gathering = null;
            if (!find.Whole) { return; }
            lastFound = find.Best == null ? 0 : 1;
            if (find.Best != null && StillFits(find.Best) && !Busy(find.Best.Item) && Running(null) < MaxMoves) { Want(find.Best, now); }
        }

        /// <summary>The whole look now (without the board, or without the frame driver).</summary>
        private static Move FindGather(Character character)
        {
            var find = new GatherFind();
            foreach (var _ in GatherSteps(character, find)) { }
            return find.Best;
        }

        /// <summary>
        /// The stack this bot should gather next: the biggest step toward home (main cabinet first), nearest the bot. One stack
        /// per kind of item and cabinet is looked at, <see cref="GatherBudget"/> per scan, the cabinets in turns, <see cref="GatherSlice"/>
        /// per step. What was moved between two steps is left out. A kind without a main cabinet yet gets it here, as with every
        /// put-away (<see cref="PlanFor"/> tags the cabinet): that choice stands, also when the look is dropped half done.
        /// </summary>
        private static IEnumerable<int> GatherSteps(Character character, GatherFind find)
        {
            // The bot's own place only: the station's chores are the station's (its staffing is HomeScope's).
            var place = HomeScope.PlaceOf(character.Submarine);
            var list = boxes.Values.Where(b => b.Place == place && !b.Kit && !b.Item.Removed && b.Container?.Inventory != null).ToList();
            double map = mapUntil;
            var at = character.WorldPosition;
            float bestGain = 0f, bestDistance = float.MaxValue;
            int looked = 0, pause = GatherSlice;
            try
            {
                Look.Begin(character, place);
                for (int n = 0; n < list.Count && looked < GatherBudget; n++)
                {
                    var from = list[(gatherCursor + n) % list.Count];
                    // 2.25.0: a locked cabinet is left as it is, unless the players set it (then what isn't meant for it comes out).
                    if ((from.Item.HasTag(SecureTag) && !IsAssigned(from.Item)) || !Look.Access(from.Item, character) || !from.Item.IsInteractable(character)) { continue; }
                    var seen = new HashSet<ItemPrefab>();
                    foreach (var item in from.Container.Inventory.AllItems.ToList())
                    {
                        if (looked >= pause)
                        {
                            pause = looked + GatherSlice;
                            Look.End();
                            yield return looked;
                            if (character.Removed || character.CurrentHull == null || HomeScope.PlaceOf(character.Submarine) != place || mapUntil != map) { yield break; }
                            Look.Begin(character, place);
                        }
                        if (item.Container != from.Item || !seen.Add(item.Prefab)) { continue; }
                        if (Empties.InBin(item) || !Movable(item, character, GameClock.Now) || Busy(item) || NeedsRefill(item, out _)) { continue; }
                        looked++;
                        var step = GatherStep(item, character, from);
                        if (step == null) { continue; }
                        var (to, gain, toward) = step.Value;
                        if (moves.Exists(m => m.To.Item == to.Item)) { continue; }
                        float distance = Vector2.Distance(at, from.Item.WorldPosition);
                        if (gain < bestGain || (gain == bestGain && distance >= bestDistance)) { continue; }
                        bestGain = gain;
                        bestDistance = distance;
                        find.Best = new Move { Item = item, From = from, To = to, Want = HomeZone(item.Prefab), Gather = true, Count = StackOf(item), Toward = toward };
                    }
                    if (n == list.Count - 1 || looked >= GatherBudget) { gatherCursor = (gatherCursor + n + 1) % list.Count; }
                }
                find.Whole = true;
            }
            finally { Look.End(); }
        }

        /// <summary>
        /// Where this item, lying in <paramref name="from"/>, should be gathered to (null: it stays): <see cref="HomeFor"/>'s
        /// answer if that is a step home by <see cref="Worth"/> and the whole stack fits; and how big a step it is.
        /// </summary>
        private static (Box To, float Gain, string Toward)? GatherStep(Item item, Character character, Box from)
        {
            var origin = HomeScope.Origin(item, quiet: true);
            // The other home place's: the carry-back takes it home, not a move within this place.
            if (origin != HomePlace.Away && origin != from.Place) { return null; }
            if (StaysAboard(from, item)) { return null; }
            var list = Candidates(item, character, from.Place, origin, null, from);
            if (list.Count == 0) { return null; }
            var target = Best(list);
            if (target.Box == from) { return null; }
            // 2.22.7 (12-18, S7-3, <StockFixes shelfswap>): a shelf's last free slot stays free for the next spent one.
            if (LastShelfSlot(item, target.Box.Item)) { return null; }
            var here = list.FirstOrDefault(c => c.Box == from);
            if (here.Box != null && here.Tier != SetForOthers && !from.Mobile)
            {
                // 2.26.1: at home already, whatever the kind's main cabinet is (2.25.0 said so only of a main cabinet the players set).
                if (InOwnPlace(from.Container, item)) { return null; }
                // 2.26.1: from one cabinet of a room to another is no step home, but to one labelled for it or set by the players for it.
                if (target.Tier != 1 && target.Label <= here.Label && from.Item.CurrentHull == target.Box.Item.CurrentHull && AssignedFor(target.Box, KindOf(item.Prefab)) != Assigned.ForThis) { return null; }
            }
            int hereTier = here.Box == null ? 7 : here.Tier;
            int hereSame = here.Box == null ? StackOf(item) : here.Same;
            if (!Worth(hereTier, hereSame, target.Tier, target.Same)) { return null; }
            if (target.Box.Container.Inventory.HowManyCanBePut(item.Prefab) < StackOf(item)) { return null; }
            float gain = target.Tier < hereTier ? hereTier - target.Tier : 0.5f;
            return (target.Box, gain, Toward(target.Tier, target.Box));
        }

        /// <summary>
        /// A move is a step home (the hysteresis): to the main cabinet, to the item's own labelled cabinet or onto a stack of
        /// the same item in its zone when that is better than where it lies; into its zone only from another zone or a crate;
        /// between two stacks of its zone only onto the bigger one. Never between two overflow cabinets.
        /// </summary>
        internal static bool Worth(int hereTier, int hereSame, int toTier, int toSame)
        {
            // 2.25.0: out of a cabinet the players set for other things, to any cabinet that isn't.
            if (hereTier == SetForOthers) { return toTier <= 5; }
            if (toTier < hereTier && toTier <= 2) { return true; }
            if (toTier == 3 && hereTier >= 5) { return true; }
            return toTier == 2 && hereTier == 2 && toSame > hereSame;
        }

        private static string Toward(int tier, Box to) => tier switch
        {
            CraftSet => "小艇自己的那一份",
            -1 when IsColdBox(to.Item) => "冷藏容器",
            0 => "主櫃",
            1 => "它專用的櫃子",
            2 => "同種的那一疊",
            _ => $"{Name(to.Zone)}的櫃子"
        };

        /// <summary>
        /// Once per tick: the harbor's step, the zones' room (2.22.7) and the wanted moves no pass has found again. How a move
        /// ended is its board job's (Settle, from Storage.Board.cs): a finished one stays put for 10 minutes; one called away
        /// is tried again in a minute; a cabinet the bot couldn't get to is left out for that bot; anything else (a 120 s
        /// timeout included) waits 20 minutes, and what fell on the floor goes to the floor sweep.
        /// </summary>
        internal static void Update()
        {
            StepHarbor();
            double now = GameClock.Now;
            TakeGather(now);
            // 2.22.7 (K2): the zones' room every 30 s; the moves end through their board jobs (Storage.Board.cs: Closed).
            StepRoom(now);
            DropStale(now);
        }

        /// <summary>
        /// Why a trip still on the list is taken off: too long at it, or (not a failure of its own) it waited behind other
        /// work all that time, or the bot can't go now.
        /// </summary>
        internal static string WhyOff(AIObjectiveManager manager, AIObjective objective, bool running, double timeout) =>
            !running ? "人走不開" : manager.CurrentObjective != objective ? $"一直在做 {Executor.Trips.Describe(manager.CurrentObjective)}" : $"{timeout:0} 秒還沒做完";

        /// <summary>A move's run ended with <paramref name="cause"/> (its board job's Closed): judged and said (quietly, B6).</summary>
        private static void Settle(Move job, EndCause cause, string reason, double now)
        {
            var item = job.Item;
            if (item.Container == job.To.Item || item.RootContainer == job.To.Item)
            {
                moved++;
                if (job.Refill)
                {
                    refills++;
                    // Full again it goes to its own home like any other, not to stay on the shelf as a player's placing.
                    item.RemoveTag(PlacedTag);
                }
                if (job.Gather) { gathered++; }
                // Hysteresis: what was just carried somewhere isn't carried on for a while.
                skip[item] = now + GatherHold;
                if (job.Sale)
                {
                    toSalePile++;
                    NoteSold(job, now);
                }
                string what = job.Sale ? "搬去待售櫃" : job.Gather ? "集中完成" : job.Rotate ? "騰位完成" : "歸位完成";
                Note($"[CWP 收納] {what}：{item.Name} → {Where(job.To)}（{Name(job.To.Zone)}）", Color.LightGreen, change: false);
                return;
            }
            // 2.26.0: somebody else has it (EndCause.Taken): no failure either, and nothing lies on the floor.
            if (!job.TimedOut && (BoardJobs.Interrupted(cause) || cause == EndCause.Taken))
            {
                skip[item] = now + InterruptHold;
                Note($"[CWP 收納] {(job.Gather ? "集中" : "歸位")}被打斷：{job.Bot?.Name} / {item.Name}（{reason}）→ 之後再搬", Color.LightBlue, change: false);
                return;
            }
            failedMoves++;
            bool onBot = item.GetRootInventoryOwner() == job.Bot;
            bool floor = item.ParentInventory == null;
            string why;
            if (onBot && job.Bot != null && Vector2.Distance(job.Bot.WorldPosition, job.To.Item.WorldPosition) > AtCabinet && !job.To.Item.Removed &&
                job.To.Container?.Inventory?.CanBePut(item) == true && !GotNoCloser(job.Bot, job.To.Item, job.StartGap))
            {
                // FIXPLAN-1218 S7-1 (<StockFixes noplace>): stopped far away but closer than it set off: on its way, not lost.
                why = $"還沒走到 {Where(job.To)}（比出發時近），這個櫃子照樣可用";
            }
            else if (onBot && job.Bot != null && Vector2.Distance(job.Bot.WorldPosition, job.To.Item.WorldPosition) > AtCabinet && !job.To.Item.Removed &&
                job.To.Container?.Inventory?.CanBePut(item) == true)
            {
                // Never got there although the cabinet still has room: no way to it for this bot.
                LeaveOut(job.Bot, job.To.Item, cause, job.HeldSince);
                why = $"走不到 {Where(job.To)}，這個櫃子先不給 {job.Bot.Name} 用";
            }
            else if (job.To.Item.Removed || job.To.Container?.Inventory?.CanBePut(item) != true)
            {
                why = $"{Where(job.To)} 滿了或不見了";
            }
            else
            {
                why = string.IsNullOrEmpty(reason) ? "原因不明" : reason;
            }
            if (!floor) { skip[item] = now + SkipTime; }
            string where = onBot ? "還在身上，之後收好" : item.Container != null ? $"在 {item.Container.Name}" : "放在地上";
            Note($"[CWP 收納] {(job.Gather ? "集中" : "歸位")}沒完成：{job.Bot?.Name} / {item.Name}（{where}；{why}）→ {(floor ? "交給地板巡查收" : "20 分鐘內不再搬它")}", Color.Orange, change: false);
        }
    }
}
