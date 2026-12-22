using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Gathering scattered stock (2.20.7, &lt;Storage gather&gt;): in peace idle bots move one stack at a time toward where
    /// <see cref="HomeFor"/> would put it now, with hysteresis so that nothing is carried back and forth: only to the main
    /// cabinet, to the item's own labelled cabinet, onto a bigger stack of the same item in its zone, or out of another
    /// zone (or a crate) into its own zone; never between two overflow cabinets, and an item moved stays put for a while.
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
        private static int gatherCursor;

        /// <summary>
        /// The stack this bot should gather next: the biggest step toward home (main cabinet first), nearest the bot. One stack
        /// per kind of item and cabinet is looked at, <see cref="GatherBudget"/> per scan, the cabinets in turns.
        /// </summary>
        private static Move FindGather(Character character, double now)
        {
            // The bot's own place only: the station's chores are the station's (its staffing is HomeScope's).
            var place = HomeScope.PlaceOf(character.Submarine);
            var list = boxes.Values.Where(b => b.Place == place && !b.Item.Removed && b.Container?.Inventory != null).ToList();
            if (list.Count == 0) { return null; }
            var targets = new HashSet<Item>(moves.Select(m => m.To.Item));
            Move best = null;
            float bestGain = 0f, bestDistance = float.MaxValue;
            int looked = 0;
            for (int n = 0; n < list.Count && looked < GatherBudget; n++)
            {
                var from = list[(gatherCursor + n) % list.Count];
                // 2.25.0: a locked cabinet is left as it is, unless the players set it (then what isn't meant for it comes out).
                if ((from.Item.HasTag(SecureTag) && !IsAssigned(from.Item)) || !from.Item.HasAccess(character) || !from.Item.IsInteractable(character)) { continue; }
                var seen = new HashSet<ItemPrefab>();
                foreach (var item in from.Container.Inventory.AllItems.ToList())
                {
                    if (!seen.Add(item.Prefab) || Empties.InBin(item) || !Movable(item, character, now) || Busy(item) || NeedsRefill(item, out _)) { continue; }
                    looked++;
                    var step = GatherStep(item, character, from);
                    if (step == null) { continue; }
                    var (to, gain, toward) = step.Value;
                    if (targets.Contains(to.Item)) { continue; }
                    float distance = Vector2.Distance(character.WorldPosition, from.Item.WorldPosition);
                    if (gain < bestGain || (gain == bestGain && distance >= bestDistance)) { continue; }
                    bestGain = gain;
                    bestDistance = distance;
                    best = new Move { Item = item, From = from, To = to, Want = HomeZone(item.Prefab), Gather = true, Count = StackOf(item), Toward = toward };
                }
                if (n == list.Count - 1 || looked >= GatherBudget) { gatherCursor = (gatherCursor + n + 1) % list.Count; }
            }
            return best;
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
            var list = Candidates(item, character, from.Place, origin, null, from);
            if (list.Count == 0) { return null; }
            var target = Best(list);
            if (target.Box == from) { return null; }
            // 2.22.7 (12-18, S7-3, <StockFixes shelfswap>): a shelf's last free slot stays free for the next spent one.
            if (LastShelfSlot(item, target.Box.Item)) { return null; }
            var here = list.FirstOrDefault(c => c.Box == from);
            // 2.25.0: a player's cabinet gets what is put away from now on; what lies in the cabinet labelled for it stays there.
            if (here.Box != null && here.Tier != SetForOthers && here.Label >= 2 && AssignedFor(target.Box, KindOf(item.Prefab)) == Assigned.ForThis) { return null; }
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
            double now = Timing.TotalTime;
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
                if (job.Refill) { refills++; }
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
            if (!job.TimedOut && BoardJobs.Interrupted(cause))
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
                MarkUnreachable(job.Bot, job.To.Item);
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
