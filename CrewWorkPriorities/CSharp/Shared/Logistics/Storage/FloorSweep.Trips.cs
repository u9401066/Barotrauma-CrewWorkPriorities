using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a floor sweep run ended (2.22.7: the board job's Closed, with its EndCause; 2.22.6 judged the same in its Settle):
    /// put away; called away (no penalty: an interruption cause, or the peace gone); picked up but the cabinet was full or
    /// out of reach (the cabinet is left out for that bot, tidying puts the item away); or never picked up (that item waits
    /// longer each time, and a kind failing again and again waits as a kind). A stuck bot's obstacle clear is settled here too.
    /// </summary>
    internal static partial class FloorSweep
    {
        /// <summary>Within this of the cabinet (pixels) the bot got there.</summary>
        private const float AtCabinet = 250f;

        /// <summary>The run of an item's sweep ended (leased or legacy) with <paramref name="cause"/>.</summary>
        private static void Closed(Sweep s, Character bot, EndCause cause, string why)
        {
            if (s.Bot == null || bot != s.Bot) { return; }
            double now = Timing.TotalTime;
            s.Bot = null;
            var item = s.Item;
            if (item.Removed) { return; }
            looseSince.Remove(item);
            var container = item.Container;
            if (container != null && container != s.Bag && item.GetRootInventoryOwner() is not Character)
            {
                swept++;
                skip.Remove(item);
                prefabFails.Remove(item.Prefab);
                Log.Detail(LogArea.Logistics, $"[CWP 地板] {bot.Name} 把{s.From}的 {item.Name} 收進 {container.Name} @ {Storage.HullName(container.CurrentHull)}", Color.LightGreen);
                return;
            }
            bool onBot = item.GetRootInventoryOwner() == bot;
            if ((!s.TimedOut && BoardJobs.Interrupted(cause)) || !ShipMode.Gate(ShipGate.Chores))
            {
                // Called away: no penalty; on the bot it is tidying's, on the floor it stays due.
                Log.Detail(LogArea.Logistics, $"[CWP 地板] {bot.Name} 收{s.From}的 {item.Name} 被打斷（{why}）→ " + (onBot ? "還在身上，收納會再處理" : "之後再收"), Color.LightBlue);
                return;
            }
            failed++;
            if (onBot && s.Target != null && Storage.Settings.Homes)
            {
                // Picked up, not put in: the cabinet's fault, not the item's. Tidying puts it away (elsewhere).
                Log.Key(LogArea.Logistics, $"[CWP 地板] {bot.Name} 沒收好 {item.Name}（還在身上，收納會再處理；{CabinetTrouble(bot, s.Target, item, s.StartGap)}）", Color.Orange);
                return;
            }
            Backoff(item, bot, now - s.Started < QuickFail, now, onBot, why);
        }

        /// <summary>
        /// An item nobody got put away: it waits longer each time (given up at once: it can't be picked up or there is no way
        /// to it, three failures' worth), and a kind failing again and again waits as a kind (the failure memory keeps that bot
        /// off it as long).
        /// </summary>
        private static void Backoff(Item item, Character bot, bool atOnce, double now, bool onBot, string why)
        {
            skip.TryGetValue(item, out var f);
            int failures = f.Failures + (atOnce ? 3 : 1);
            double wait = Math.Min(MaxBackoff, FailBackoff * (1 << Math.Min(failures - 1, 4)));
            skip[item] = (now + wait, failures);
            // 2.22.8 (W5, <BoardFixes jobswave2>): the same growing wait is this bot's failure memory on the item's job.
            if (BoardJobs.Wave2) { FailMemory.Note(bot, KeyOf(item), EndCause.Failed, now, why, (float)wait); }
            string where = onBot ? "還在身上，收納會再處理" : item.ParentInventory == null ? "還在地上" : $"在 {item.Container?.Name}";
            Log.Key(LogArea.Logistics, $"[CWP 地板] {bot?.Name} 沒收好 {item.Name}（{where}{(atOnce ? "；一開始就放棄：拿不起來或走不到" : "")}；{why}）→ {wait / 60:0} 分鐘後再試", Color.Orange);
            prefabFails.TryGetValue(item.Prefab, out var pf);
            prefabFails[item.Prefab] = (pf.Failures + 1, pf.Failures + 1 >= PrefabFailLimit ? now + PrefabSkip : pf.Until);
            if (pf.Failures + 1 != PrefabFailLimit) { return; }
            FailMemory.Note(bot, KeyOf(item), EndCause.PrefabFails, now, "這種東西一直失敗", (float)PrefabSkip);
            Log.Key(LogArea.Logistics, $"[CWP 地板] {item.Name} 這種東西連續 {PrefabFailLimit} 次收不起來 → {PrefabSkip / 60:0} 分鐘內不再派人收（省下人手收別的）", Color.Orange);
        }

        /// <summary>
        /// 2.22.8 (K4, &lt;BoardFixes helpboard&gt;): the objective of <paramref name="bot"/>'s clear of <paramref name="item"/>
        /// just started by <see cref="Clear"/> (Teamwork's board-granted 清路 runs it); null: none of this bot's.
        /// </summary>
        internal static AIObjective ClearObjective(Item item, Character bot) => ClearOf(item) is ClearJob job && job.Bot == bot ? job.Objective : null;

        /// <summary>The obstacle clear under way for an item (null: none).</summary>
        private static ClearJob ClearOf(Item item)
        {
            foreach (var j in clears)
            {
                if (j.Item == item) { return j; }
            }
            return null;
        }

        /// <summary>
        /// A stuck bot's obstacle clears (2.22.6's Settle for them, unchanged): done when picked up (or put away); dropped after
        /// the timeout or when the bot is gone; not picked up and not called away: the item waits as a failed sweep would.
        /// </summary>
        private static void SettleClears(double now)
        {
            for (int i = clears.Count - 1; i >= 0; i--)
            {
                var job = clears[i];
                var manager = (job.Bot?.AIController as HumanAIController)?.ObjectiveManager;
                bool present = manager != null && manager.Objectives.Contains(job.Objective);
                bool running = present && !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot);
                if (running && now - job.Started < JobTimeout) { continue; }
                if (present) { Executor.Trips.Drop(manager, job.Objective, running && manager.CurrentObjective == job.Objective ? TripEnd.TimedOut : TripEnd.Preempted, Storage.WhyOff(manager, job.Objective, running, JobTimeout)); }
                clears.RemoveAt(i);
                var item = job.Item;
                if (item.Removed) { continue; }
                looseSince.Remove(item);
                if (item.ParentInventory != null)
                {
                    Log.Key(LogArea.Movement, $"[CWP 卡住] {job.Bot.Name} 把{job.From}的 {item.Name} 搬開了" +
                        (item.Container != null && item.GetRootInventoryOwner() is not Character ? $"（收進 {item.Container.Name}）" : "（還在身上，收納會再處理）"), Color.LightGreen);
                    continue;
                }
                var ending = Executor.Trips.EndOf(job.Objective, manager);
                if (ending?.Interrupted == true) { continue; }
                failed++;
                Backoff(item, job.Bot, now - job.Started < QuickFail, now, false, ending?.Describe() ?? "?");
            }
        }

        /// <summary>
        /// Why the cabinet didn't take what the bot carried there: full or gone, or no way to it (then left out for that bot).
        /// FIXPLAN-1218 S7-1 (&lt;StockFixes noplace&gt;): stopped far away but closer than the item lay (<paramref name="startGap"/>):
        /// on its way, not lost, so the cabinet is not left out.
        /// </summary>
        private static string CabinetTrouble(Character bot, Item target, Item item, float startGap)
        {
            if (target.Removed || target.GetComponent<ItemContainer>()?.Inventory?.CanBePut(item) != true) { return $"{target.Name} 滿了或不見了"; }
            float gap = Vector2.Distance(bot.WorldPosition, target.WorldPosition);
            if (gap > AtCabinet && !Storage.GotNoCloser(bot, target, startGap))
            {
                return $"還在路上（離 {target.Name} 從 {startGap / 100f:0} 公尺走到 {gap / 100f:0} 公尺），這個櫃子照樣可用";
            }
            Storage.MarkUnreachable(bot, target);
            return gap > AtCabinet
                ? $"走不到 {target.Name} @ {Storage.HullName(target.CurrentHull)}，這個櫃子先不給 {bot.Name} 用"
                : $"到了 {target.Name} 卻放不進去，這個櫃子先不給 {bot.Name} 用";
        }
    }
}
