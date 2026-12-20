using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>One job at a time: started, watched, settled.</summary>
    internal static partial class AmmoStock
    {
        private static AIObjectiveManager ManagerOf(Character c) => (c?.AIController as HumanAIController)?.ObjectiveManager;

        private static void Start(Character bot, AIObjective objective, string what, Item item, double now, Action done = null, Func<string> fail = null,
            string say = null, Talk talk = Talk.Chatter)
        {
            var manager = ManagerOf(bot);
            // 2.22.2 review (spec-6): a job started after the battle (the combat flag still up) isn't held to peace.
            var when = WorldState.Holds(Cond.Peace) ? Cond.Peace : Cond.None;
            Executor.Trips.Add(manager, objective, new TripInfo(GearKind.Stock, what.Length > 24 ? what.Substring(0, 24) : what, Settings.Priority, when));
            var started = new Job { Bot = bot, Manager = manager, Objective = objective, What = what, Item = item, Since = now, Done = done, AfterBattle = when == Cond.None,
                Lease = grantLease };
            job = started;
            failReason = fail;
            // 2.22.7: a board grant is its own lease (AmmoStock.Keeper.cs); only the old pick claims an errand.
            if (grantLease == null)
            {
                // R34 legacy jobswave2 // R36 kept jobswave2 2.22.10
                RosterSweep.Claim(bot, ErrandSource.AmmoKeeper, bot.ID, $"彈藥庫存@{(what.Length > 16 ? what.Substring(0, 16) : what)}", "AmmoStock", WorkClass.Support,
                    item?.CurrentHull, objective, held: () => job == started, lapse: () => started.Lapsed = true);
            }
            Log($"[CWP 彈藥庫存] {bot.Name}：{what}{(grantLease != null ? "（工作板）" : "")}", Color.LightBlue);
            if (say != null && manager?.Objectives.Contains(objective) == true) { Speech.Say(bot, talk, Topic.AmmoStock, say, $"cwpstock{talk}", 60f); }
        }

        private static Func<string> failReason;

        /// <summary>Neither peace nor the calm after a battle, or boarders aboard, or damage control running: no keeper's job now.</summary>
        private static bool CalmOver() => !(WorldState.Holds(Cond.Peace) || AfterBattle()) || WorldState.Boarded || DamageControl.Active;

        private static void SettleJob(double now)
        {
            if (job == null) { return; }
            var o = job.Objective;
            bool alive = !job.Bot.Removed && !job.Bot.IsDead;
            bool present = job.Manager.Objectives.Contains(o);
            // 2.22.2 deep review 2: a job started after the battle has no peace condition to prune it; it ends here when the
            // vessel fights again, boarders come aboard or damage control starts (as MedicalCrafting's Quiet stop).
            bool calmOver = job.AfterBattle && CalmOver();
            if (alive && present && !o.IsCompleted && !o.Abandon && now - job.Since < JobLimit && !job.Lapsed && !calmOver) { return; }
            if (present && !o.IsCompleted) { job.Manager.Objectives.Remove(o); }
            if (o.IsCompleted)
            {
                if (job.Done != null) { job.Done(); }
                else { Log($"[CWP 彈藥庫存] {job.Bot.Name}：完成（{job.What}）", Color.LightGreen); }
            }
            else
            {
                string why = (o as AIObjectiveStockMove)?.Failure ?? (o as AIObjectiveMergeAmmo)?.Failure ?? failReason?.Invoke();
                bool interrupted = why == null && (CalmOver() || !alive || !present || (job.Lapsed && now - job.Since < JobLimit));
                // Cool down what the trip failed on (the box, the loader or shelf it couldn't reach); a skipped merge, nothing.
                var key = o switch
                {
                    AIObjectiveStockMove m when m.Failure != null => m.FailedOn,
                    AIObjectiveMergeAmmo g when g.Failure != null => g.FailedOn,
                    _ => job.Item
                };
                if (!interrupted && key != null) { cooldown[key] = now + ItemCooldown; }
                Log($"[CWP 彈藥庫存] {job.Bot.Name}：沒完成（{job.What}）：{why ?? (interrupted ? "被戰鬥或更急的事打斷" : now - job.Since >= JobLimit ? "太久沒完成" : "放棄")}", Color.Orange);
            }
            KeeperLetGo(job);
            job = null;
            failReason = null;
        }

        private static void WatchRunning(double now)
        {
            if (running == null) { return; }
            var fab = running.Fab;
            if (!fab.Item.Removed && fab.fabricatedItem == running.Recipe && now - running.Since < RunningLimit) { return; }
            var target = running.Recipe.TargetItem;
            // Only boxes that weren't in the output when the batch started are ours.
            var fresh = fab.Item.Removed || fab.OutputContainer == null
                ? new List<Item>()
                : fab.OutputContainer.Inventory.AllItems.Where(i => i.Prefab == target && !running.Before.Contains(i)).ToList();
            made.UnionWith(fresh);
            Log(fresh.Count > 0 ? $"[CWP 彈藥庫存] {fab.Item.Name} 做好了 {target.Name.Value}" : $"[CWP 彈藥庫存] {fab.Item.Name} 做 {target.Name.Value} 中斷了",
                fresh.Count > 0 ? Color.LightGreen : Color.Orange);
            if (fresh.Count > 0) { Speech.Say(running.Bot, Talk.Chatter, Topic.AmmoStock, $"{target.Name.Value}做好了，在{fab.Item.Name}。", "cwpammomade", 60f); }
            running = null;
        }

        /// <summary>
        /// A free hand in peace: idle or on something ranked below the stock work, no order, not on watch, no other
        /// CWP fetch going. Crew whose profile loads or cleans up first, then the nearest; the crafter by weapons skill.
        /// </summary>
        private static Character PickBot(Submarine mainSub, Item near, bool crafter = false)
        {
            // 2.22.7 (K4): a board grant runs the chain for its bot (the board picked who; aboard is still the keeper's rule).
            if (granted != null) { return WorldState.IsAboard(granted, mainSub) ? granted : null; }
            Character best = null;
            float bestScore = float.MinValue;
            var need = new FreeNeed(WorkKind.Errand, WorkClass.Support, Settings.Priority, near?.CurrentHull, FreeFlags.MainSub, FreeClaims.Gunner | FreeClaims.FireTeam | FreeClaims.Buddy | FreeClaims.Breach | FreeClaims.Rescuer | FreeClaims.Trip);
            foreach (var c in Character.CharacterList)
            {
                if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                var manager = ai.ObjectiveManager;
                var current = manager.CurrentObjective;
                // 2.21: the common part through the roster.
                bool legacy = WorldState.IsAvailable(c) && !Escort.HasActiveOrders(manager) && !Gunnery.IsGunner(c) && !FireFighting.IsAssigned(c) && !BuddyAid.IsHelping(c) &&
                    !SelfRescue.IsBreaching(c) && !OutsideRescue.IsRescuer(c) && Executor.Trips.Active(manager, out _) == null &&
                    !(current != null && current is not AIObjectiveIdle && current.Priority >= Settings.Priority);
                if (!RosterSweep.Free(c, need, "AmmoStock.PickBot", legacy) || !WorldState.IsAboard(c, mainSub)) { continue; }
                var profile = Config.GetProfile(c);
                float score = (profile != null && profile.Tasks.Any(t => t.Order == LoadItems || t.Order == CleanupItems) ? 15f : 0f)
                    - (near == null ? 0f : Math.Min(Distance(c, near) / 100f, 25f))
                    - (WorldState.IsCaregiver(c) ? 20f : 0f)
                    + (crafter ? 0.3f * c.GetSkillLevel(WeaponsSkill) : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best;
        }

        private static float Distance(Character bot, Item target) =>
            Math.Abs(bot.WorldPosition.X - target.WorldPosition.X) + Math.Abs(bot.WorldPosition.Y - target.WorldPosition.Y) * 2f;
    }
}
