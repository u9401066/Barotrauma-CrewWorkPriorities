using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The turret watch while under way.</summary>
    internal static partial class Gunnery
    {
        private static void UpdateWatch(Submarine mainSub, OrderPrefab prefab, double now)
        {
            string off = WorldState.Docked ? "停靠中" : WorldState.AtOutpost ? "在前哨站" : guns.Count == 0 ? "船上沒有可操作的砲塔" : null;
            if (off != null || WorldState.UndockedFor < UndockDelay)
            {
                Release(off ?? "剛離港");
                return;
            }
            // A bot the player ordered to a turret already keeps watch.
            var ordered = OrderedGunner();
            if (ordered != null)
            {
                Release($"{ordered.Name} 奉命操砲");
                return;
            }
            if (watcher != null && !WorldState.IsAvailable(watcher)) { Release($"{watcher.Name} 無法行動"); }
            if (watcher != null && !Config.IsManagedBot(watcher)) { Release($"{watcher.Name} 不再由本模組管理"); }
            if (watcher != null && WorldState.IsCaregiver(watcher) && SeriousPatient()) { Release($"{watcher.Name} 是醫官，有傷患要看"); }
            if (watcher != null && (Casualty.IsWounded(watcher) || Triage.OffDuty(watcher))) { Release($"{watcher.Name} 傷勢嚴重（{Triage.SignsText(watcher) ?? "重傷"}），先去治療"); }
            if (watcher != null)
            {
                Maintain(mainSub, prefab, now);
                return;
            }
            // In combat the profiles man the turrets; the watch only fills in when nobody does.
            if (WorldState.InCombat && guns.Any(g => g.Gunner != null)) { return; }
            var (bot, gun) = PickWatcher(mainSub, now, exclude: null, freeOnly: false);
            if (bot == null)
            {
                Note("[CWP] 砲塔值班：目前沒有可以站崗的 bot（都有玩家指令、無法行動或沒有可用砲塔）", Color.Orange);
                return;
            }
            if (Assign(bot, gun, prefab, now))
            {
                string toward = gun.Facing >= MinFacing ? $"（{Toward(gun, mainSub)}）" : "";
                Log($"[CWP] 砲塔值班：{bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）→ {gun.Name}{toward}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"我去{gun.Name}值班{toward}。", "cwpwatch", 300f);
            }
        }

        private static void Maintain(Submarine mainSub, OrderPrefab prefab, double now)
        {
            var manager = ManagerOf(watcher);
            var gun = GunOf(watch);
            if (manager == null) { return; }
            // The watch fell through (unreachable, abandoned): skip that turret for a while and set it up again.
            if (watch == null || watch.Abandon || !manager.Objectives.Contains(watch))
            {
                if (gun != null) { failed[gun.Item] = now + FailCooldown; }
                string why = gun == null ? "到不了砲塔" : LostReason(gun, watcher);
                Log($"[CWP] 砲塔值班：{watcher.Name} @ {gun?.Name ?? "砲塔"} 值不了班（{why}），重新安排", Color.Orange);
                watcher = null;
                watch = null;
                awaySince = double.NaN;
                return;
            }
            // Someone else took the turret (a player at the periscope, a better gunner), or it ran dry: watch from a free one nearby.
            bool dry = gun != null && TurretAmmo.IsDry(gun.Item);
            if (gun != null && (dry || gun.Busy || (gun.Gunner != null && gun.Gunner != watcher)))
            {
                var other = PickGun(watcher, now, exclude: gun);
                if (other != null && Retarget(watcher, watch, other, prefab))
                {
                    Log($"[CWP] 砲塔值班：{gun.Name} {(dry ? "沒彈藥了" : "有人使用")}，{watcher.Name} 改到 {other.Name}", Color.LightBlue);
                }
                return;
            }
            // Peace: the crew knows where hostiles are -> the watch moves to the turret facing them.
            if (!WorldState.InCombat && gun != null && Facing(watcher, gun, now) is Gun better)
            {
                lastMove[watcher] = now;
                if (Retarget(watcher, watch, better, prefab))
                {
                    Log($"[CWP] 砲塔值班：{Toward(better, mainSub)} → {watcher.Name} 從 {gun.Name} 改到 {better.Name}", Color.LightBlue);
                    return;
                }
            }
            // Peace, nothing known out there, underway: watch the way ahead (that's where new trouble comes from).
            if (!WorldState.InCombat && gun != null && Ahead(watcher, gun, mainSub, now) is Gun ahead)
            {
                lastMove[watcher] = now;
                if (Retarget(watcher, watch, ahead, prefab))
                {
                    Log($"[CWP] 砲塔值班：船往{Bearing(mainSub.Velocity)}開、沒有敵蹤 → {watcher.Name} 從 {gun.Name} 改到 {ahead.Name}（看前方）", Color.LightBlue);
                    return;
                }
            }

            var current = manager.CurrentObjective;
            if (current == watch)
            {
                awaySince = double.NaN;
                return;
            }
            // In combat the profiles and the gunner placement decide; a crisis needs every hand.
            if (WorldState.InCombat || DamageControl.Level >= 2) { return; }
            if (double.IsNaN(awaySince))
            {
                awaySince = now;
                return;
            }
            if (now - awaySince < HandoverDelay) { return; }
            var (bot, next) = PickWatcher(mainSub, now, exclude: watcher, freeOnly: true);
            string what = Managed.Describe(current);
            if (bot == null)
            {
                Note($"[CWP] 砲塔值班暫停：{watcher.Name} 在處理 {what}，沒有空閒的人接手", Color.Orange);
                return;
            }
            var old = watcher;
            Release(null);
            if (Assign(bot, next, prefab, now))
            {
                Log($"[CWP] 值班交接：{old.Name} 去處理 {what} → {bot.Name}（武器 {bot.GetSkillLevel(WeaponsSkill):0}）接手 {next.Name}", Color.LightBlue);
                Speech.Say(bot, Talk.Chatter, Topic.Gunnery, $"{old.DisplayName}去忙了，{next.Name}我來顧。", "cwpwatchswap", 120f);
            }
        }

        /// <summary>Best bot for the watch: weapons skill, gunnery in its profile, close to a free turret, not busy.</summary>
        private static (Character bot, Gun gun) PickWatcher(Submarine mainSub, double now, Character exclude, bool freeOnly)
        {
            // The medic only on a crew with no other hands, and never with a serious patient waiting (as for the posts).
            var pick = PickWatcher(mainSub, now, exclude, freeOnly, medics: false);
            if (pick.bot != null) { return pick; }
            int others = Character.CharacterList.Count(c => c != exclude && Config.IsManagedBot(c) && WorldState.IsAvailable(c) && WorldState.IsInside(c, mainSub) && !WorldState.IsCaregiver(c));
            return MedicMayMan(others, SeriousPatient()) ? PickWatcher(mainSub, now, exclude, freeOnly, medics: true) : (null, null);
        }

        private static (Character bot, Gun gun) PickWatcher(Submarine mainSub, double now, Character exclude, bool freeOnly, bool medics)
        {
            Character best = null;
            Gun bestGun = null;
            float bestScore = float.MinValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == exclude || !Config.IsManagedBot(c) || !WorldState.IsAvailable(c) || !WorldState.IsInside(c, mainSub)) { continue; }
                if (WorldState.IsCaregiver(c) != medics) { continue; }
                if (c.AIController is not HumanAIController ai || Casualty.IsWounded(c) || Triage.OffDuty(c)) { continue; }
                var manager = ai.ObjectiveManager;
                var profile = Config.GetProfile(c);
                if (profile == null || Escort.HasActiveOrders(manager)) { continue; }
                var current = manager.CurrentObjective;
                bool busy = current != null && current.Priority >= Settings.WatchPriority;
                if (busy && freeOnly) { continue; }
                var gun = PickGun(c, now, exclude: null);
                if (gun == null) { continue; }
                float score = c.GetSkillLevel(WeaponsSkill)
                    + (profile.Tasks.Any(t => t.Order == OperateWeapons) ? 15f : 0f)
                    - Math.Min(Distance(c, gun.Controller.Item) / 100f, 25f)
                    - (busy ? 30f : 0f)
                    - (WorldState.IsCaregiver(c) ? 20f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                    bestGun = gun;
                }
            }
            return (best, bestGun);
        }

        /// <summary>The usable turret nobody else is on facing known hostiles the most, else covering the way ahead, else the closest.</summary>
        private static Gun PickGun(Character bot, double now, Gun exclude) =>
            guns.Where(g => g != exclude && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now))
                .OrderByDescending(g => g.Facing >= MinFacing ? g.Facing : 0f)
                .ThenByDescending(g => Settings.WatchAhead && Submarine.MainSub is Submarine sub && Moving(sub) && CoversHeading(g, sub.Velocity))
                .ThenBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();

        private static bool Moving(Submarine sub) => sub.Velocity.LengthSquared() >= HeadingSpeed * HeadingSpeed;

        /// <summary>The turret can aim along the sub's heading.</summary>
        private static bool CoversHeading(Gun g, Vector2 velocity) =>
            velocity.LengthSquared() > 0.0001f && g.Turret.IsWithinAimingRadius(g.Item.WorldPosition + Vector2.Normalize(velocity) * 2000f);

        /// <summary>Nothing known out there and the watch's turret can't aim ahead: a free one that can (null = stay).</summary>
        private static Gun Ahead(Character bot, Gun gun, Submarine mainSub, double now)
        {
            if (!Settings.WatchAhead || !Moving(mainSub) || guns.Any(g => g.Facing >= MinFacing)) { return null; }
            if (lastMove.TryGetValue(bot, out double t) && now - t < HeadingHold) { return null; }
            var v = mainSub.Velocity;
            if (CoversHeading(gun, v)) { return null; }
            return guns.Where(g => g != gun && !g.Busy && (g.Gunner == null || g.Gunner == bot) && Usable(g, bot, now) && CoversHeading(g, v))
                .OrderBy(g => Distance(bot, g.Controller.Item))
                .FirstOrDefault();
        }

        internal static string Bearing(Vector2 v) => Bearings[BearingIndex(v)];

        /// <summary>One of the 8 <see cref="Bearings"/> (0 = right, counter-clockwise).</summary>
        private static int BearingIndex(Vector2 v)
        {
            int i = (int)Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4));
            return (i + 8) % 8;
        }

        /// <summary>The barrel points at <paramref name="pos"/> within <see cref="BeamHalf"/>.</summary>
        private static bool InBeam(Gun g, Vector2 pos)
        {
            Vector2 to = pos - g.Item.WorldPosition;
            float angle = (float)Math.Atan2(to.Y, to.X);
            return Math.Abs(MathUtils.GetShortestAngle(angle, -g.Turret.BarrelRotation)) <= BeamHalf;
        }
    }
}
