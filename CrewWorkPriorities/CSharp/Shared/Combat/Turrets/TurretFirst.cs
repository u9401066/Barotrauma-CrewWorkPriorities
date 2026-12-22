// 2.22.2 K3 (SPEC-2.22.2-ADDENDUM §20.4, switch <IncidentFixes turretfirst>): while an enemy vessel fires (its incident is
// Working), our gunners take its firing turret first. No new patch: the aim runs inside Gunnery's existing
// Turret.CrewAIOperate postfix (Gunnery.SweepPostfix), and every shot still passes FiringLanes' Turret.TryLaunch guard.
// Ref R17: Turret.cs CrewAIOperate, IsPointingTowards, CheckLineOfSight, CanShoot, HasPowerToShoot (API use).
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The firing turret first (§20.4): for each enemy turret that launched in the last 10 s on a vessel in Working, a bot
    /// of ours at a turret that can reach it (the round's reach, vanilla's aiming arc) with no crewmate in the line aims at the
    /// mount and fires when vanilla's own checks allow (pointing at it, the line of sight hits the enemy sub, not ours).
    /// APPROX A14: a hit on the mount damages the turret item and can kill its operator through the breach; the operator sits
    /// at the controller inside the hull and is never aimed at.
    /// </summary>
    internal static class TurretFirst
    {
        /// <summary>One enemy turret that fired lately: the item, who operates it, seconds since its launch (EnemyVessel fills them).</summary>
        internal readonly struct Firing
        {
            /// <summary>The turret's item.</summary>
            public readonly Item Item;
            /// <summary>The able hostile at its controls (null: nobody seated, its own AI).</summary>
            public readonly Character Operator;
            /// <summary>Seconds since its last launch when it was read.</summary>
            public readonly float Since;

            /// <summary>The firing turret.</summary>
            public Firing(Item item, Character op, float since)
            {
                Item = item;
                Operator = op;
                Since = since;
            }
        }

        /// <summary>One of our turrets' current pick.</summary>
        private sealed class Pick
        {
            /// <summary>The enemy turret aimed at (null: none reachable).</summary>
            public Item Target;
            /// <summary>When it was picked (picked again after <see cref="Repick"/> s).</summary>
            public double At;
            /// <summary>2.22.2 deep review 4: since when the gun points at the target and vanilla's shot test fails (NaN: not).</summary>
            public double BlockedSince = double.NaN;
            /// <summary>2.22.2 deep review 4: enemy turrets (item ID) this gun could not hit, and until when they are not picked.</summary>
            public readonly Dictionary<int, double> Skip = new Dictionary<int, double>();
        }

        /// <summary>Seconds a pick is kept before it is looked at again.</summary>
        private const double Repick = 0.5;
        /// <summary>Half-width (px) of the line to the mount a crewmate out in the water must keep clear of.</summary>
        private const float LaneMargin = 150f;
        /// <summary>Half-width gained per px along the line (the spread).</summary>
        private const float LaneWiden = 0.05f;
        /// <summary>Vanilla's consideration radius in CrewAIOperate (px): no pick beyond it when the round's reach is unknown.</summary>
        private const float MaxReach = 10000f;
        /// <summary>Seconds pointed at the target with no good shot (terrain or another body in the line) before it is let go.</summary>
        private const double BlockedAfter = 2.0;
        /// <summary>Seconds a target let go is not picked again by that gun (vanilla's own targeting runs meanwhile).</summary>
        private const double SkipFor = 10.0;

        /// <summary>The firing enemy turrets of the vessels in Working (refreshed once a second).</summary>
        private static readonly List<Firing> firing = new List<Firing>();
        /// <summary>Our turrets' picks.</summary>
        private static readonly Dictionary<Turret, Pick> picks = new Dictionary<Turret, Pick>();
        /// <summary>Pairs (our turret, enemy turret) already journalled.</summary>
        private static readonly HashSet<(int, int)> said = new HashSet<(int, int)>();
        /// <summary>When the list was last refreshed (a list older than <see cref="Stale"/> s is not used: the incident stopped feeding it).</summary>
        private static double refreshedAt = double.NegativeInfinity;
        /// <summary>Seconds after which an unrefreshed list is ignored.</summary>
        private const double Stale = 2.0;
        /// <summary>Times one of our turrets took a firing turret this round (the live check reads it).</summary>
        internal static int Pairings { get; private set; }

        /// <summary>Round start.</summary>
        internal static void Reset()
        {
            firing.Clear();
            picks.Clear();
            said.Clear();
            facing.Clear();
            Pairings = 0;
            refreshedAt = double.NegativeInfinity;
        }

        /// <summary>Starts this second's list (EnemyVessel.Feed): forgets last second's firing turrets.</summary>
        internal static void Clear()
        {
            firing.Clear();
            refreshedAt = Timing.TotalTime;
        }

        /// <summary>A firing turret of a vessel in Working (only while &lt;IncidentFixes turretfirst&gt; is on).</summary>
        internal static void Add(in Firing f)
        {
            if (f.Item != null && !f.Item.Removed && f.Item.Condition > 0f) { firing.Add(f); }
        }

        /// <summary>The firing turrets now (read-only: the live check).</summary>
        internal static IReadOnlyList<Firing> Now => firing;

        /// <summary>
        /// From Gunnery.SweepPostfix (Turret.CrewAIOperate, after vanilla): a managed bot of ours at the controls of one of
        /// our turrets aims at the firing turret it can reach and fires when vanilla's own tests say the shot is good. True:
        /// it aimed (the sweep stays off). Nothing while nothing fires (turretfirst is retired in 2.22.9, always on).
        /// </summary>
        internal static bool Aim(Turret turret, Character character)
        {
            if (firing.Count == 0 || turret?.Item == null || character == null) { return false; }
            if (!Config.IsAuthority || !Config.IsManagedBot(character) || !HomeScope.IsHome(turret.Item.Submarine)) { return false; }
            if (character.SelectedItem?.GetComponent<Controller>() == null) { return false; }
            double now = Timing.TotalTime;
            if (now - refreshedAt > Stale) { return false; }
            if (!picks.TryGetValue(turret, out var pick))
            {
                pick = new Pick { At = double.NegativeInfinity };
                picks[turret] = pick;
            }
            if (now - pick.At >= Repick)
            {
                pick.At = now;
                var chosen = Choose(turret, character, pick, now);
                if (chosen != pick.Target) { pick.BlockedSince = double.NaN; }
                pick.Target = chosen;
            }
            var target = pick.Target;
            if (target == null || target.Removed || target.Condition <= 0f) { return false; }
            Vector2 at = target.WorldPosition;
            if (turret.IsPointingTowards(at) && turret.HasPowerToShoot())
            {
                // 2.22.2 deep review 4: pointed at it with no good shot (terrain or another body in the line) for a while:
                // let it go for a time, so vanilla's own targeting takes over instead of the gun staying pinned and silent.
                if (GoodShot(turret, target)) { pick.BlockedSince = double.NaN; }
                else if (double.IsNaN(pick.BlockedSince)) { pick.BlockedSince = now; }
                else if (now - pick.BlockedSince >= BlockedAfter)
                {
                    pick.Skip[target.ID] = now + SkipFor;
                    pick.Target = null;
                    pick.At = double.NegativeInfinity;
                    pick.BlockedSince = double.NaN;
                    Journal.Note("射界", $"打不到敵船砲塔 {target.Name}（射線被擋住）→ {GunName(turret)} {character.Name} 先照原版瞄準 {SkipFor:0} 秒");
                    return false;
                }
            }
            character.CursorPosition = character.Submarine != null ? at - character.Submarine.Position : at;
            if (!double.IsNaN(pick.BlockedSince) || !turret.IsPointingTowards(at) || !turret.HasPowerToShoot()) { return true; }
            character.SetInput(InputType.Shoot, hit: true, held: true);
            return true;
        }

        /// <summary>One of the enemy turrets that fired lately is within this turret's round's reach and arc (2.25.2: it can fight back).</summary>
        internal static bool Reaches(Turret turret) => Target(turret) != null;

        /// <summary>A mount this near (m) to where a round first meets its sub's hull is on our side of it (APPROX A-25.21: it stands a little off the wall).</summary>
        private const float MountDepth = 3f;
        /// <summary>Per pair (our turret, enemy turret): whether the mount faces us, and when that was looked at (reused for 2 s).</summary>
        private static readonly Dictionary<(int, int), (double At, bool Faces)> facing = new Dictionary<(int, int), (double, bool)>();

        /// <summary>The line from our turret to the enemy's mount meets the enemy's own hull only at the mount: one on the far side of that hull can't be hit from here.</summary>
        private static bool Faces(Turret turret, Item mount)
        {
            double now = Timing.TotalTime;
            var key = (turret.Item.ID, mount.ID);
            // R20 hold: the answer's age per pair
            if (facing.TryGetValue(key, out var known) && now - known.At < 2.0) { return known.Faces; }
            bool faces = true;
            if (mount.Submarine is Submarine sub)
            {
                // In the target sub's own frame, as vanilla's shot test looks at it (GoodShot).
                Vector2 to = ConvertUnits.ToSimUnits(mount.WorldPosition) - sub.SimPosition;
                var body = turret.CheckLineOfSight(ConvertUnits.ToSimUnits(turret.Item.WorldPosition) - sub.SimPosition, to);
                faces = body == null || Vector2.Distance(Submarine.LastPickedPosition, to) <= MountDepth;
            }
            if (facing.Count > 128) { facing.Clear(); }
            facing[key] = (now, faces);
            return faces;
        }

        /// <summary>The enemy turret that fired last of those within this turret's round's reach and arc and on our side of its hull (null: none); 2.25.2, the spotter's.</summary>
        internal static Item Target(Turret turret)
        {
            if (firing.Count == 0 || turret?.Item == null || Timing.TotalTime - refreshedAt > Stale) { return null; }
            Item best = null;
            float since = float.MaxValue;
            var round = TurretRounds.RoundOf(turret);
            float reach = round != null ? TurretRounds.ReachOf(turret, round).Reach : 0f;
            if (reach <= 0f) { reach = MaxReach; }
            foreach (var f in firing)
            {
                if (f.Item.Removed || f.Item.Condition <= 0f || f.Since >= since) { continue; }
                if (Vector2.Distance(turret.Item.WorldPosition, f.Item.WorldPosition) <= reach && turret.IsWithinAimingRadius(f.Item.WorldPosition) && Faces(turret, f.Item)) { (best, since) = (f.Item, f.Since); }
            }
            return best;
        }

        /// <summary>
        /// The firing turret this one takes (null: none): within the round's reach (TurretRounds; vanilla's 100 m when not
        /// known) and vanilla's aiming arc (Turret.IsWithinAimingRadius), no crewmate of ours out in the water in the line;
        /// the most recent launch first, then the nearest; not one this gun could not hit lately (<see cref="Pick.Skip"/>).
        /// Journalled once per pair.
        /// </summary>
        private static Item Choose(Turret turret, Character character, Pick mine, double now)
        {
            var from = turret.Item.WorldPosition;
            var round = TurretRounds.RoundOf(turret);
            float reach = round != null ? TurretRounds.ReachOf(turret, round).Reach : 0f;
            if (reach <= 0f) { reach = MaxReach; }
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < firing.Count; i++)
            {
                var f = firing[i];
                if (f.Item.Removed || f.Item.Condition <= 0f) { continue; }
                if (mine.Skip.TryGetValue(f.Item.ID, out double until) && now < until) { continue; }
                var to = f.Item.WorldPosition;
                float dist = Vector2.Distance(from, to);
                if (dist > reach || !turret.IsWithinAimingRadius(to) || !LaneClear(from, to, dist, character)) { continue; }
                bool newer = best < 0 || f.Since < firing[best].Since - 1f;
                if (newer || (Math.Abs(f.Since - firing[best].Since) <= 1f && dist < bestDist))
                {
                    best = i;
                    bestDist = dist;
                }
            }
            if (best < 0) { return null; }
            var pick = firing[best];
            if (said.Add((turret.Item.ID, pick.Item.ID)))
            {
                Pairings++;
                string op = pick.Operator != null ? $"{pick.Operator.Name} 操作，" : "";
                Journal.Note("射界", $"優先打敵船砲塔：{pick.Item.Name}（{op}{pick.Since:0} 秒前開火）→ {GunName(turret)} {character.Name}", always: true);
            }
            return pick.Item;
        }

        /// <summary>
        /// No crewmate out in the water or aboard the enemy vessel (FiringLanes.AtRisk) within the line from the turret to the
        /// target. 2.22.8 K5 (FIXPLAN-1218 8C-1's remainder, &lt;CombatFixes lanewall&gt;): seen from the line's nearest point,
        /// so a welder behind an intact wall section is not in the way (AtRisk applies the wall test only with that point).
        /// </summary>
        private static bool LaneClear(Vector2 from, Vector2 to, float length, Character gunner)
        {
            if (length < 1f) { return true; }
            var dir = (to - from) / length;
            foreach (var c in Character.CharacterList)
            {
                if (!FiringLanes.InCone(c.WorldPosition, from, dir, length, LaneMargin, LaneWiden, out float along)) { continue; }
                Vector2? toward = Fixes.LaneWall.On ? from + dir * MathHelper.Clamp(along, 0f, length) : (Vector2?)null;
                if (FiringLanes.AtRisk(c, gunner, toward)) { return false; }
            }
            return true;
        }

        /// <summary>
        /// Vanilla's own shot test for a target on another sub (Turret.CrewAIOperate, ds_all.cs 254455-254481 @ v1.15.40.0):
        /// the line of sight in world space and in the target sub's frame, each passed through Turret.CanShoot with
        /// targetSubmarines (never our own sub, a wreck, a friendly team's sub); the target sub's line must hit something.
        /// </summary>
        private static bool GoodShot(Turret turret, Item target)
        {
            var sub = target.Submarine;
            if (sub == null) { return false; }
            Vector2 firing = turret.GetFiringPosition();
            Vector2 end = firing + turret.GetBarrelDirection() * Math.Max(turret.AIRange, Vector2.Distance(firing, target.WorldPosition) + 100f);
            Vector2 start = ConvertUnits.ToSimUnits(firing), stop = ConvertUnits.ToSimUnits(end);
            var body = turret.CheckLineOfSight(start, stop);
            var targetBody = turret.CheckLineOfSight(start - sub.SimPosition, stop - sub.SimPosition);
            return turret.CanShoot(targetBody, default, targetSubmarines: true) && (body == null || turret.CanShoot(body, default, targetSubmarines: true));
        }

        /// <summary>Our turret's name as the gunnery calls it ("脈衝鐳射（下左）"), else the item's.</summary>
        private static string GunName(Turret turret)
        {
            foreach (var g in Gunnery.Guns)
            {
                if (g.Turret == turret) { return g.Name; }
            }
            return turret.Item.Name;
        }
    }
}
