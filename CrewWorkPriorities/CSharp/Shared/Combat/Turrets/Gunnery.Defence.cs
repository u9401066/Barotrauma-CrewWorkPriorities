using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Interrupt a turret without dismissing a player's order. Danger follows the periscope room, not the barrel.</summary>
    internal static partial class Gunnery
    {
        private const double PostClearDelay = 3.0;
        private const float PostReach = 250f;
        private const string PostAlarm = "砲位遇襲";

        private sealed class PostDefence
        {
            public double Until;
            public double NextCall;
            public Character Enemy;
        }

        /// <summary>Already filtered for a live hostile aboard our vessel. A room report cannot see through a bulkhead.</summary>
        internal static bool PostDanger(bool sameRoom, bool knownHere, bool visible, bool hit, float distanceSquared) =>
            sameRoom ? knownHere || visible || hit : distanceSquared <= PostReach * PostReach && (visible || hit);

        private static bool DefenceOn => Config.Enabled && Config.IsAuthority && (PostsOn || WatchOn);

        internal static bool DefendingPost(Character bot) => bot != null && DefenceOn &&
            Mine.postDefences.TryGetValue(bot, out var defence) && GameClock.Now < defence.Until;

        private static bool RoomBlocked(Hull room, double now) =>
            room != null && Mine.blockedPosts.TryGetValue(room, out double until) && now < until;

        private static bool PostBlocked(Gun gun, double now) => RoomBlocked(SiteOf(gun), now);

        /// <summary>Both ordered and autonomous tasks wait. Never drop the order or turn off a safe gun elsewhere.</summary>
        internal static bool PausesGun(AIObjective objective)
        {
            if (objective is not AIObjectiveOperateItem op || op.Component is not Turret || !DefenceOn || !Config.IsManagedBot(op.character)) { return false; }
            if (DefendingPost(op.character)) { return true; }
            if (Mine.blockedPosts.Count == 0) { return false; }
            var scope = op.GetTarget() as Controller ?? GunOf(op)?.Controller;
            return RoomBlocked(scope?.Item?.CurrentHull, GameClock.Now);
        }

        private static Hull GunRoom(Character c) => c?.CurrentHull ?? c?.AnimController?.CurrentHull;

        private static bool Boarder(Character enemy) =>
            HomeScope.HostileHere(enemy) && enemy.Enabled && !enemy.InDetectable && !enemy.IsIncapacitated;

        /// <summary>Use the crew's fresh room reports to close the seat to replacements, even if its gunner went down.</summary>
        private static void DefendPosts(double now)
        {
            if (!DefenceOn || !Cadence.Due(ref Mine.nextDefence, now, 0.25)) { return; }
            foreach (var enemy in WorldState.Intruders)
            {
                if (Boarder(enemy) && Awareness.Known(Awareness.Kind.Intruder, enemy) &&
                    GunRoom(enemy) is Hull room && WorldState.IsCrewSub(room.Submarine))
                {
                    Mine.blockedPosts[room] = now + PostClearDelay;
                }
            }
            foreach (var bot in Roster.Bots)
            {
                if (!Config.IsManagedBot(bot) || !WorldState.IsAble(bot) ||
                    GunRoom(bot) is not Hull room || !WorldState.IsCrewSub(room.Submarine)) { continue; }
                CheckPost(bot, room, now);
            }
        }

        private static void CheckPost(Character bot, Hull room, double now)
        {
            var ai = (HumanAIController)bot.AIController;
            var current = ai.ObjectiveManager?.CurrentObjective;
            var op = current as AIObjectiveOperateItem;
            if (op?.Component is not Turret) { op = null; }
            var seat = bot.SelectedItem != null || bot.SelectedSecondaryItem != null ? GunOf(bot) : null;
            if (op == null && seat == null && !posts.ContainsKey(bot) && !KeepsSeat(bot) && bot != mate && !DefendingPost(bot)) { return; }
            if (Facts.Unavailable(bot, renewing: true)) { return; }
            var assigned = posts.TryGetValue(bot, out var post) ? post.Gun : bot == watcher ? GunOf(watch)
                : bot == mate ? GunOf(mateWatch) : bot == relieved ? GunOf(relievedWatch) : null;
            var gun = seat ?? GunOf(op) ?? assigned;
            var scope = seat?.Controller ?? op?.GetTarget() as Controller ?? gun?.Controller;
            var enemy = ImmediateBoarder(bot, room, current, now, out bool reported);
            bool exposed = enemy != null || reported;
            if (!exposed && !DefendingPost(bot) && !RoomBlocked(scope?.Item?.CurrentHull, now) && !PostBlocked(assigned, now)) { return; }

            // Release the real controller before the next objective acts, including for a manually ordered gunner.
            if (scope?.Item != null && !scope.Item.Removed)
            {
                // Controller.Select for its own user toggles off, calling vanilla CancelUsing and freeing the limbs.
                if (scope.User == bot) { scope.Select(bot); }
                if (bot.SelectedItem == scope.Item) { bot.SelectedItem = null; }
                if (bot.SelectedSecondaryItem == scope.Item) { bot.SelectedSecondaryItem = null; }
            }
            if (op?.Component is Turret active && active.User == bot) { active.User = null; }
            if (gun?.Turret?.User == bot) { gun.Turret.User = null; }
            if (post != null) { ReleasePost(bot, PostAlarm); }
            if (bot == mate) { ReleaseMate(PostAlarm); }
            if (bot == watcher) { Release(PostAlarm); }
            if (bot == relieved) { EndRelieved(PostAlarm); }
            if (gun?.Gunner == bot) { (gun.Gunner, gun.Objective) = (null, null); }
            if (op != null || seat != null || assigned != null) { ai.SortTimer = 0f; }
            if (!exposed) { return; } // A held room must never renew its own quiet period.

            Mine.blockedPosts[room] = now + PostClearDelay;
            if (!Mine.postDefences.TryGetValue(bot, out var defence) || now >= defence.Until)
            {
                Mine.postDefences[bot] = defence = new PostDefence();
                Journal.Note("射界", $"{bot.Name}：砲位遇襲，離開潛望鏡自衛");
                ai.SortTimer = 0f;
            }
            defence.Until = now + PostClearDelay;
            if (enemy == null || now < defence.NextCall) { return; } // R20 instance: retry this gunner's distress call
            defence.NextCall = now + 1.0;
            defence.Enemy = enemy;
            CloseCombat.CallPostHelp(bot, enemy);
            if (ai.ObjectiveManager == null || CombatRoles.CurrentCombats(bot).Any() ||
                Casualty.IsWounded(bot) || Triage.OffDuty(bot) || (WorldState.IsCaregiver(bot) && SeriousPatient()) ||
                (op == null && ai.ObjectiveManager.CurrentOrder is not AIObjectiveOperateItem { Component: Turret } && Escort.HasActiveOrders(ai.ObjectiveManager))) { return; }
            ai.AddCombatObjective(AIObjectiveCombat.CombatMode.Defensive, enemy, 0f,
                abortCondition: _ => !DefendingPost(bot) || defence.Enemy != enemy || !Boarder(enemy) ||
                    GunRoom(bot) != room || GunRoom(enemy)?.Submarine != room.Submarine);
        }

        /// <summary>An actual hit or line of sight is needed for a combat target. A warning alone only interrupts gunnery.</summary>
        private static Character ImmediateBoarder(Character bot, Hull room, AIObjective current, double now, out bool reported)
        {
            bool warned = false;
            reported = false;
            bool Danger(Character enemy, bool hit)
            {
                if (!Boarder(enemy) || GunRoom(enemy) is not Hull here || here.Submarine != room.Submarine) { return false; }
                float distance = Vector2.DistanceSquared(bot.WorldPosition, enemy.WorldPosition);
                bool visible = !hit && (here == room || distance <= PostReach * PostReach) && bot.CanSeeTarget(enemy);
                bool known = here == room && Awareness.KnowsIntruderAt(bot, enemy, room);
                if (!PostDanger(here == room, known, visible, hit, distance)) { return false; }
                warned |= known;
                return visible || hit;
            }

            if (InjuryLog.LastHostileHitBy(bot, out var attacker, out double at) && now - at <= 1.5 && Danger(attacker, true)) { return attacker; }
            if (current is AIObjectiveCombat combat && Danger(combat.Enemy, false)) { return combat.Enemy; }
            foreach (var enemy in WorldState.Intruders)
            {
                if (Danger(enemy, false)) { return enemy; }
            }
            reported = warned;
            return null;
        }
    }
}
