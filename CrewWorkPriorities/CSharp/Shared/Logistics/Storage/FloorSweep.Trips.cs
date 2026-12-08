using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// How a floor sweep trip ended: put away; called away (no penalty: <see cref="Managed.EndOf"/>); picked up but the
    /// cabinet was full or out of reach (the cabinet is left out for that bot, tidying puts the item away); or never
    /// picked up (that item waits longer each time, and a kind failing again and again waits as a kind).
    /// </summary>
    internal static partial class FloorSweep
    {
        /// <summary>Within this of the cabinet (pixels) the bot got there.</summary>
        private const float AtCabinet = 250f;

        private static void Settle(double now)
        {
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var job = jobs[i];
                var manager = (job.Bot?.AIController as HumanAIController)?.ObjectiveManager;
                bool present = manager != null && manager.Objectives.Contains(job.Objective);
                bool running = present && !job.Objective.Abandon && job.Bot.IsBot && WorldState.IsAvailable(job.Bot);
                if (running && now - job.Started < JobTimeout) { continue; }
                if (present) { Managed.Drop(manager, job.Objective, running && manager.CurrentObjective == job.Objective ? ManagedEnd.TimedOut : ManagedEnd.Preempted, Storage.WhyOff(manager, job.Objective, running, JobTimeout)); }
                jobs.RemoveAt(i);
                var item = job.Item;
                if (item.Removed) { continue; }
                looseSince.Remove(item);
                if (job.Obstacle && item.ParentInventory != null)
                {
                    DebugConsole.NewMessage($"[CWP 卡住] {job.Bot.Name} 把{job.From}的 {item.Name} 搬開了" +
                        (item.Container != null && item.GetRootInventoryOwner() is not Character ? $"（收進 {item.Container.Name}）" : "（還在身上，收納會再處理）"), Color.LightGreen);
                    continue;
                }
                var container = item.Container;
                if (container != null && container != job.Bag && item.GetRootInventoryOwner() is not Character)
                {
                    swept++;
                    skip.Remove(item);
                    prefabFails.Remove(item.Prefab);
                    DebugConsole.NewMessage($"[CWP 地板] {job.Bot.Name} 把{job.From}的 {item.Name} 收進 {container.Name} @ {Storage.HullName(container.CurrentHull)}", Color.LightGreen);
                    continue;
                }
                var ending = Managed.EndOf(job.Objective, manager);
                bool onBot = job.Bot != null && item.GetRootInventoryOwner() == job.Bot;
                if (ending?.Interrupted == true || !WorldState.Holds(Cond.Peace) || DamageControl.Active)
                {
                    // Called away: no penalty; on the bot it is tidying's, on the floor it stays due.
                    DebugConsole.NewMessage($"[CWP 地板] {job.Bot?.Name} 收{job.From}的 {item.Name} 被打斷（{(ending?.Interrupted == true ? ending.Describe() : "不是平時了")}）→ " +
                        (onBot ? "還在身上，收納會再處理" : "之後再收"), Color.LightBlue);
                    continue;
                }
                failed++;
                if (onBot && job.Target != null && Storage.Settings.Homes)
                {
                    // Picked up, not put in: the cabinet's fault, not the item's. Tidying puts it away (elsewhere).
                    DebugConsole.NewMessage($"[CWP 地板] {job.Bot.Name} 沒收好 {item.Name}（還在身上，收納會再處理；{CabinetTrouble(job, item)}）", Color.Orange);
                    continue;
                }
                skip.TryGetValue(item, out var s);
                // Given up at once: it can't be picked up or there is no way to it; no point in coming back soon.
                bool atOnce = now - job.Started < QuickFail;
                int failures = s.Failures + (atOnce ? 3 : 1);
                double wait = Math.Min(MaxBackoff, FailBackoff * (1 << Math.Min(failures - 1, 4)));
                skip[item] = (now + wait, failures);
                string where = onBot ? "還在身上，收納會再處理" : item.ParentInventory == null ? "還在地上" : $"在 {item.Container?.Name}";
                DebugConsole.NewMessage($"[CWP 地板] {job.Bot?.Name} 沒收好 {item.Name}（{where}{(atOnce ? "；一開始就放棄：拿不起來或走不到" : "")}；{ending?.Describe() ?? "?"}）→ {wait / 60:0} 分鐘後再試", Color.Orange);
                prefabFails.TryGetValue(item.Prefab, out var pf);
                prefabFails[item.Prefab] = (pf.Failures + 1, pf.Failures + 1 >= PrefabFailLimit ? now + PrefabSkip : pf.Until);
                if (pf.Failures + 1 == PrefabFailLimit)
                {
                    DebugConsole.NewMessage($"[CWP 地板] {item.Name} 這種東西連續 {PrefabFailLimit} 次收不起來 → {PrefabSkip / 60:0} 分鐘內不再派人收（省下人手收別的）", Color.Orange);
                }
            }
        }

        /// <summary>Why the cabinet didn't take what the bot carried there: full or gone, or no way to it (then left out for that bot).</summary>
        private static string CabinetTrouble(Job job, Item item)
        {
            var target = job.Target;
            if (target.Removed || target.GetComponent<ItemContainer>()?.Inventory?.CanBePut(item) != true) { return $"{target.Name} 滿了或不見了"; }
            Storage.MarkUnreachable(job.Bot, target);
            return Vector2.Distance(job.Bot.WorldPosition, target.WorldPosition) > AtCabinet
                ? $"走不到 {target.Name} @ {Storage.HullName(target.CurrentHull)}，這個櫃子先不給 {job.Bot.Name} 用"
                : $"到了 {target.Name} 卻放不進去，這個櫃子先不給 {job.Bot.Name} 用";
        }
    }
}
