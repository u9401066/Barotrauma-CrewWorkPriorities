using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Putting a bot at a turret, moving it and taking it off again.</summary>
    internal static partial class Gunnery
    {
        private static bool Usable(Gun g, Character bot, double now) =>
            !g.Item.Removed && g.Item.Condition > 0f && g.Controller.Item.IsInteractable(bot) && !TurretAmmo.IsDry(g.Item) &&
            !(failed.TryGetValue(g.Item, out double until) && now < until);

        private static bool Assign(Character bot, Gun gun, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            var created = Create(bot, manager, gun, prefab);
            if (created == null)
            {
                failed[gun.Item] = now + FailCooldown;
                return false;
            }
            // Leftover turret tasks (from the last fight) would compete with the watch.
            DropTurretTasks(bot, manager, created);
            watcher = bot;
            watch = created;
            awaySince = double.NaN;
            lastNote = null;
            // A new shift: its own clock, and the roster lists it from now on.
            stint = 0.0;
            stayNoted = double.NaN;
            if (!stood.ContainsKey(bot)) { stood[bot] = 0.0; }
            return true;
        }

        /// <summary>
        /// Ends the watch. In combat the turret task stays (the profile's gunnery takes it over); in peace the bot is no
        /// gunner from this moment on, so the ammunition, armory and recharge work can have it at their next check.
        /// </summary>
        private static void Release(string reason)
        {
            CancelIncoming(null);
            Drop(ref watchLease, LeaseEnd.Released, reason ?? "值班結束");
            if (watcher == null)
            {
                watch = null;
                if (reason != null) { ReleaseMate(reason); }
                return;
            }
            var manager = ManagerOf(watcher);
            if (manager != null && watch != null && !WorldState.InCombat)
            {
                manager.Objectives.Remove(watch);
                foreach (var g in guns.Where(g => g.Gunner == watcher))
                {
                    g.Gunner = null;
                    g.Objective = null;
                }
            }
            if (reason != null) { Log($"[CWP] 砲塔值班解除：{reason}", Color.LightGreen); }
            // The watch ends for a reason (docked, ordered, off): its second gunner too; a handover keeps it.
            if (reason != null) { ReleaseMate(reason); }
            offAt[watcher] = GameClock.Now;
            stint = 0.0;
            stayNoted = double.NaN;
            watcher = null;
            watch = null;
            awaySince = double.NaN;
            lastNote = null;
        }

        private static Character OrderedGunner() => Character.CharacterList.FirstOrDefault(c =>
            c.IsBot && WorldState.IsAvailable(c) && c.AIController is HumanAIController ai &&
            ai.ObjectiveManager.CurrentOrders.Any(o => o?.Objective is AIObjectiveOperateItem op && op.Component is Turret));

        /// <summary>Points the bot's turret task at another turret (a new task, the old one removed).</summary>
        private static bool Retarget(Character bot, AIObjectiveOperateItem old, Gun gun, OrderPrefab prefab)
        {
            var manager = ManagerOf(bot);
            if (manager == null) { return false; }
            var created = Create(bot, manager, gun, prefab);
            if (created == null) { return false; }
            if (old != null && old != created) { manager.Objectives.Remove(old); }
            if (old != null && old == watch) { watch = created; }
            if (old != null && old == mateWatch) { mateWatch = created; }
            if (old != null && posts.TryGetValue(bot, out var post) && post.Objective == old)
            {
                postObjectives.Remove(old);
                post.Objective = created;
                post.Gun = gun;
                // A new turret: its own cold clock (a stale one from the old turret would drop the plan-hold pin at once).
                if (old != created) { post.ColdSince = double.NaN; }
                postObjectives.Add(created);
            }
            return true;
        }

        private static AIObjectiveOperateItem Create(Character bot, AIObjectiveManager manager, Gun gun, OrderPrefab prefab)
        {
            var own = manager.Objectives.OfType<AIObjectiveOperateItem>().FirstOrDefault(o => o.Component == gun.Turret);
            if (own != null) { return own; }
            var option = prefab.Options.Any() ? prefab.Options.First() : Identifier.Empty;
            var order = new Order(prefab, option, gun.Item, prefab.GetTargetItemComponent(gun.Item), orderGiver: bot);
            if (manager.CreateObjective(order, 1f) is not AIObjectiveOperateItem created || created.Abandon || !created.CanBeCompleted) { return null; }
            manager.AddObjective(created);
            return manager.Objectives.Contains(created) ? created : null;
        }
    }
}
