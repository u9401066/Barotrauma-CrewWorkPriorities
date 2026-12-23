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

        /// <summary>
        /// Moves the better gunner to the hotter turret: a swap when both are seated at turrets close to each other,
        /// or a move to an unmanned hot turret nearby. One change per round, confirmed on two checks in a row.
        /// </summary>
        private static void Place(OrderPrefab prefab, double now)
        {
            Gun bestFrom = null, bestTo = null;
            float bestGain = 0f;
            foreach (var from in guns)
            {
                var a = from.Gunner;
                if (a == null || !Movable(a, from, now)) { continue; }
                float skillA = a.GetSkillLevel(WeaponsSkill);
                foreach (var to in guns)
                {
                    if (to == from || to.Busy || to.Threat < MinThreat || to.Threat < from.Threat * ThreatRatio) { continue; }
                    if (!Usable(to, a, now) || !Near(a, to.Controller.Item)) { continue; }
                    float gain;
                    var b = to.Gunner;
                    if (b == null) { gain = (to.Threat - from.Threat) * Math.Max(skillA, 1f); }
                    else
                    {
                        if (!Movable(b, to, now) || !Near(b, from.Controller.Item)) { continue; }
                        float diff = skillA - b.GetSkillLevel(WeaponsSkill);
                        if (diff < Settings.SwapSkill || diff <= 0f) { continue; }
                        gain = (to.Threat - from.Threat) * diff;
                    }
                    if (gain > bestGain)
                    {
                        bestGain = gain;
                        bestFrom = from;
                        bestTo = to;
                    }
                }
            }
            if (bestFrom == null)
            {
                pending = null;
                return;
            }
            var gunner = bestFrom.Gunner;
            var other = bestTo.Gunner;
            string key = $"{gunner.ID}>{bestTo.Item.ID}";
            if (pending != key)
            {
                pending = key;
                return;
            }
            pending = null;
            float threatFrom = bestFrom.Threat, threatTo = bestTo.Threat;
            if (!Move(gunner, bestFrom.Objective, bestTo, prefab, now)) { return; }
            if (other == null)
            {
                Log($"[CWP] 砲手調度：{gunner.Name}（武器 {gunner.GetSkillLevel(WeaponsSkill):0}）{bestFrom.Name} → {bestTo.Name}（威脅 {threatFrom:0.#} → {threatTo:0.#}）", Color.LightBlue);
                return;
            }
            Move(other, bestTo.Objective, bestFrom, prefab, now);
            Log($"[CWP] 砲手調度：{gunner.Name}（武器 {gunner.GetSkillLevel(WeaponsSkill):0}）↔ {other.Name}（武器 {other.GetSkillLevel(WeaponsSkill):0}）：" +
                $"{gunner.Name} 去 {bestTo.Name}（威脅 {threatTo:0.#}），{other.Name} 去 {bestFrom.Name}（威脅 {threatFrom:0.#}）", Color.LightBlue);
        }

        /// <summary>Seated at the turret, not moved recently, and not pinned to tagged turrets by its profile.</summary>
        private static bool Movable(Character bot, Gun gun, double now)
        {
            if (lastMove.TryGetValue(bot, out double t) && now - t < Settings.SwapHold) { return false; }
            // 2.20.7: the watch and its second gunner follow the threat's bearing themselves.
            if (Settings.Plan && (bot == watcher || bot == mate)) { return false; }
            if (!bot.IsAnySelectedItem(gun.Controller.Item) || gun.Objective == null) { return false; }
            var entry = Config.GetProfile(bot)?.Find(gun.Objective, out _);
            return entry == null || entry.TargetTag.IsEmpty;
        }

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
