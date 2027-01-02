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
            !DefendingPost(bot) && !PostBlocked(g, now) && !g.Item.Removed && g.Item.Condition > 0f && g.Controller.Item.IsInteractable(bot) && !TurretAmmo.IsDry(g.Item) &&
            !(failed.TryGetValue(g.Item, out double until) && now < until);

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
