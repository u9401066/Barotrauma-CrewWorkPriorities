using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The sub's turrets: how they are worked, what they can hit, what is out there.</summary>
    internal static partial class Gunnery
    {
        private static void Scan(Submarine mainSub, OrderPrefab prefab, double now)
        {
            if (now < nextScan && guns.All(g => !g.Item.Removed)) { return; }
            nextScan = now + ScanInterval;
            // Keep the same Gun objects: posts and the watch hold on to them.
            var known = new Dictionary<Item, Gun>();
            foreach (var g in guns) { known[g.Item] = g; }
            guns.Clear();
            foreach (var item in prefab.GetMatchingItems(mainSub, mustBelongToPlayerSubOrOutpost: false, requiredTeam: mainSub.TeamID))
            {
                if (item.Removed || !WorldState.IsCrewSub(item.Submarine) || item.GetComponent<Turret>() is not Turret turret) { continue; }
                var controller = item.FindController(prefab.ControllerTags);
                if (controller == null) { continue; }
                if (!known.TryGetValue(item, out var gun)) { gun = new Gun { Item = item }; }
                gun.Turret = turret;
                gun.Controller = controller;
                guns.Add(gun);
            }
            foreach (var g in guns)
            {
                Vector2 d = g.Item.WorldPosition - mainSub.WorldPosition;
                // Whole words, not two put together: each has its text in every language.
                string side = d.X < -100f ? (d.Y > 100f ? "上左" : d.Y < -100f ? "下左" : "左")
                    : d.X > 100f ? (d.Y > 100f ? "上右" : d.Y < -100f ? "下右" : "右")
                    : d.Y > 100f ? "上" : d.Y < -100f ? "下" : "中";
                g.Name = $"{g.Item.Name}（{side}）";
            }
            // Same model on the same side: number them.
            foreach (var group in guns.GroupBy(g => g.Name).Where(x => x.Count() > 1))
            {
                int i = 1;
                foreach (var g in group) { g.Name += $"#{i++}"; }
            }
        }

        /// <summary>
        /// Per turret: threat (known hostiles in range it can aim at, weighted by strength and distance), facing
        /// (known hostiles in its arc at any distance) and who is on it.
        /// </summary>
        private static void Survey(Submarine mainSub, double now)
        {
            foreach (var g in guns)
            {
                g.Threat = 0f;
                g.Facing = 0f;
                g.Lead = null;
                g.AmmoThreat = null;
                g.LeadScore = 0f;
                g.Gunner = null;
                g.Objective = null;
                g.Busy = false;
            }
            if (guns.Count == 0) { return; }
            bool aware = Awareness.Enabled;
            if (aware) { Spot(mainSub, now); }
            foreach (var enemy in Character.CharacterList)
            {
                // 2.21.1 (6b): a contact out of sight for longer than ContactMemory but within the track horizon still tells
                // where to look (facing, a turret's lead) by where it was last seen; it adds no threat (nothing to fire at).
                if (!Outside(enemy) || (aware && !Tracked(enemy, now))) { continue; }
                bool stale = aware && !Known(enemy, now);
                // Awareness off: the watch still only turns to hostiles within sonar range.
                bool far = !aware && Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) > Sonar.DefaultSonarRange;
                float weight = Weight(enemy);
                bool big = IsBoss(enemy);
                bool inWatch = big && !stale && Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) <= Settings.BossRange;
                Vector2 shift = stale ? PosOf(enemy, now) - enemy.WorldPosition : Vector2.Zero;
                foreach (var g in guns)
                {
                    // A boss is as long as the sub: its nearest part the turret can aim at counts, not its centre.
                    if (!AimPoint(g, enemy, big, shift, out Vector2 aim)) { continue; }
                    float reach = Math.Max(g.Turret.AIRange, 1000f) * ThreatReach;
                    float dist = Vector2.Distance(aim, g.Item.WorldPosition);
                    // Closer counts more: x1.5 point blank, x0.5 at the edge of the range, fading beyond it.
                    float score = weight * (dist <= reach ? 1.5f - dist / reach : 0.5f * reach / dist);
                    if (dist <= reach && !stale)
                    {
                        g.Threat += score;
                        if (inWatch && (g.AmmoThreat == null || g.Turret.currentTarget == enemy)) { g.AmmoThreat = enemy; }
                    }
                    if (far) { continue; }
                    g.Facing += score;
                    if (score > g.LeadScore)
                    {
                        g.LeadScore = score;
                        g.Lead = enemy;
                    }
                }
            }
            // 2.21.0 with the Gun kind on: a player at a turret through PlayerWatch (one definition, a grace after they leave).
            // How long a player has sat there is kept for the watch too: it comes off a player's turret.
            bool board = GunOn;
            bool track = board || WatchOn;
            foreach (var g in guns)
            {
                var player = track ? PlayerAtGun(g) : null;
                if (player != null && board) { g.Busy = true; }
                if (player == null) { playerSince.Remove(g.Item); }
                else if (!playerSince.ContainsKey(g.Item)) { playerSince[g.Item] = now; }
            }
            foreach (var c in Character.CharacterList)
            {
                if (c.Removed || c.IsDead || !Sides.IsCrew(c)) { continue; }
                if (!c.IsBot)
                {
                    if (board && PlayerWatch.IsHuman(c)) { continue; }
                    foreach (var g in guns.Where(g => c.IsAnySelectedItem(g.Controller.Item))) { g.Busy = true; }
                    continue;
                }
                // At a dock the watch only waits at his periscope: he counts as no gunner (Gunnery.Seat.cs).
                if (c.AIController is not HumanAIController ai || !WorldState.IsAvailable(c) || OnlyWaits(c)) { continue; }
                if (ai.ObjectiveManager.CurrentObjective is not AIObjectiveOperateItem op || op.Component is not Turret turret) { continue; }
                var gun = guns.FirstOrDefault(g => g.Turret == turret);
                if (gun == null) { continue; }
                if (gun.Gunner == null && Config.IsManagedBot(c) && !ai.ObjectiveManager.IsOrder(op))
                {
                    gun.Gunner = c;
                    gun.Objective = op;
                }
                else { gun.Busy = true; }
            }
        }

        /// <summary>
        /// A hostile the turrets could fight: not aboard us or in our own station docked to us, not a monster inside a wreck
        /// or another sub (<see cref="TurretTarget"/>), nor (2.26.2) one the docked station ignores (HomeScope.IgnoredOutside).
        /// </summary>
        private static bool Outside(Character enemy) =>
            HomeScope.HostileHere(enemy) && enemy.AITurretPriority > 0f && !HomeScope.IgnoredOutside(enemy) && TurretTarget(Joined(enemy.Submarine), enemy.IsHuman, enemy.CurrentHull != null);

        /// <summary>One of our subs, or our own station connected to the main sub (<see cref="Sheltered"/>).</summary>
        private static bool Joined(Submarine sub) =>
            Sheltered(WorldState.IsCrewSub(sub), HomeScope.PlaceOf(sub) == HomePlace.Station,
                sub != null && Submarine.MainSub is Submarine main && sub.IsConnectedTo(main));

        /// <summary>
        /// Where the turrets never aim (checked by cwp:selftest): our subs, and our own station while it is docked to us
        /// (whatever &lt;Home&gt; says). Another outpost or a pirate base we are docked to is as it was in 2.20.5.
        /// </summary>
        internal static bool Sheltered(bool crewSub, bool ownStation, bool connected) => crewSub || (ownStation && connected);

        /// <summary>
        /// The turret target rule on plain values: never in one of our subs or our own station docked to them (2.20.6: a
        /// hostile human inside the station we are docked to was a turret target, shot at through the station; the fix
        /// doesn't depend on the &lt;Home&gt; switch); a human anywhere else, a creature only out in the water. Checked by cwp:selftest.
        /// </summary>
        internal static bool TurretTarget(bool joined, bool human, bool inHull) => !joined && (human || !inHull);

        /// <summary>
        /// Where the turret would aim at <paramref name="enemy"/>: its centre, or for a boss its nearest limb in the arc; every
        /// point moved by <paramref name="shift"/> (zero, or from where it is to where the crew last saw it, 6b).
        /// </summary>
        private static bool AimPoint(Gun g, Character enemy, bool big, Vector2 shift, out Vector2 aim)
        {
            aim = enemy.WorldPosition + shift;
            if (!big || enemy.AnimController?.Limbs == null)
            {
                return g.Turret.IsWithinAimingRadius(aim);
            }
            float best = float.MaxValue;
            bool found = false;
            foreach (var limb in enemy.AnimController.Limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed) { continue; }
                var p = limb.WorldPosition + shift;
                if (!g.Turret.IsWithinAimingRadius(p)) { continue; }
                float d = Vector2.DistanceSquared(p, g.Item.WorldPosition);
                if (d < best)
                {
                    best = d;
                    aim = p;
                    found = true;
                }
            }
            return found;
        }
    }
}
