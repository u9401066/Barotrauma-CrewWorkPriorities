// 2.22.6.1 hotfix H5 (FIXPLAN-1218 §1 H5; <CombatFixes muzzlefrom lanewall>): where a turret's round leaves, what shields a
// crewmate from it, and the bot gunner's gate on the same lane. ColliderHalf (then ColliderHalfWidth) and Attr moved here from
// FiringLanes.cs (its 400-line limit).
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The muzzle lane (2.22.6.1 H5). On 12-18 a welder under the player's pulse laser was "在砲口前 0 公尺" for 50 s, and bot
    /// gunners held fire eight times for welders inside: the lane began at the pivot with a lane-wide box behind it, and the
    /// gate was a 2.5 m circle round the pivot. Vanilla spawns the round at Turret.GetFiringPosition (the barrel's end:
    /// the pulse laser's firingoffset 220 × scale 0.5, 1.1 m ahead of its pivot), or at the first wall a ray from the pivot to
    /// it hits (Turret.Launch: Submarine.PickBody, Cat1, not its own sub's body; ds_all.cs 253729-253734 @ v1.15.40.0).
    /// </summary>
    internal static partial class FiringLanes
    {
        /// <summary>The gate's verdict per turret (s, as <see cref="HoldCache"/>): vanilla asks CanShoot many times a second.</summary>
        private static Dictionary<Turret, (double At, Character Near, float Along)> gateCache => Mine.gateCache;

        /// <summary>Where the round leaves now: the muzzle, or the first wall between the pivot and it (vanilla's PickBody in Launch).</summary>
        internal static Vector2 SpawnPoint(Turret gun, Vector2 pivot)
        {
            var muzzle = gun.GetFiringPosition();
            var own = gun.Item.Submarine;
            var body = Submarine.PickBody(ConvertUnits.ToSimUnits(pivot), ConvertUnits.ToSimUnits(muzzle), null, Physics.CollisionWall, ignoreSensors: true,
                f => !(f.Body.UserData is Submarine sub) || sub != own, allowInsideFixture: true);
            return body != null ? ConvertUnits.ToDisplayUnits(Submarine.LastPickedPosition) : muzzle;
        }

        /// <summary>The loaded round's damaging blast (px, <see cref="CloseCombat.BlastRadiusOf"/>); unknown: <see cref="UnknownExtra"/>, as its width assumes.</summary>
        internal static float BlastOf(Turret gun)
        {
            var round = TurretRounds.RoundOf(gun);
            return round == null ? UnknownExtra : CloseCombat.BlastRadiusOf(round);
        }

        /// <summary>
        /// 2.26.1: how far behind the muzzle the round reaches when it leaves (px; nothing known of it or a hitscan ray: 0). A coilgun bolt is
        /// 0.85 m long and hit the player who floated beside the barrel's end, just behind the muzzle, where the lane saw nobody.
        /// </summary>
        internal static float TailOf(Turret gun) => TurretRounds.RoundOf(gun) is ItemPrefab round ? SizeOf(round).Tail : 0f;

        /// <summary>What a round adds to the lane: across its flight, its collider and its blast; behind the muzzle, half its length.</summary>
        private static (float Side, float Tail) SizeOf(ItemPrefab round)
        {
            if (extraCache.TryGetValue(round, out var size)) { return size; }
            var (across, lengthwise) = ColliderHalf(round);
            size = (across + CloseCombat.BlastRadiusOf(round), lengthwise);
            if (extraCache.Count > 64) { extraCache.Clear(); }
            extraCache[round] = size;
            return size;
        }

        /// <summary>
        /// 2.22.6.1 H5 (lanewall): a wall or door of <paramref name="sub"/> between two world points, in the sub's own frame as
        /// vanilla checks sight (Submarine.CheckVisibility; a broken-through section, SectionBodyDisabled, is skipped).
        /// </summary>
        private static bool WallBetween(Submarine sub, Vector2 from, Vector2 to)
        {
            if (sub == null) { return false; }
            return Submarine.CheckVisibility(ConvertUnits.ToSimUnits(from - sub.Position), ConvertUnits.ToSimUnits(to - sub.Position),
                ignoreLevel: true, ignoreSubs: true, ignoreSensors: true) != null;
        }

        /// <summary>
        /// 2.22.6.1 H5 (muzzlefrom): the bot gunner's gate (CloseCombat.TurretCanShootPostfix, when vanilla decides): someone of
        /// ours (same team, human, not the gunner; never an enemy) whose limbs reach into the lane of a shot at <paramref
        /// name="to"/>: the launch's lane, from where the round leaves towards the target, as far as it plus the lane's
        /// half-width (where it lands); a round nothing is known of: <paramref name="unknownWidth"/> (&lt;CloseCombat
        /// turretmargin&gt;) wide. <paramref name="along"/>: from the muzzle (negative behind it). Kept 0.1 s per turret.
        /// </summary>
        internal static Character GateNear(Turret gun, Character user, Vector2 to, float unknownWidth, out float along)
        {
            double now = GameClock.Now;
            if (gateCache.TryGetValue(gun, out var cached) && now - cached.At < HoldCache)
            {
                along = cached.Along;
                return cached.Near;
            }
            TravelOf(gun, out float half);
            var lane = Build(gun, user, 0f, half);
            if (TurretRounds.RoundOf(gun) == null)
            {
                lane.Margin = unknownWidth;
                lane.Blast = 0f;
            }
            var d = to - lane.Muzzle;
            float distance = d.Length();
            if (distance > 1f) { lane.Dir = d / distance; }
            lane.Length = distance + lane.Margin;
            Character best = null;
            along = float.MaxValue;
            foreach (var c in Character.CharacterList)
            {
                if (c == user || c.Removed || c.IsDead || !c.IsHuman || c.TeamID != user.TeamID || !InReach(c, user, lane.Nearest(c.WorldPosition))) { continue; }
                if (lane.Holds(c, out float at) && at < along)
                {
                    along = at;
                    best = c;
                }
            }
            if (gateCache.Count > 32) { gateCache.Clear(); }
            gateCache[gun] = (now, best, along);
            return best;
        }

        /// <summary>Where along a muzzle lane, in words: "砲口前 1.2 公尺" or "砲口後 0.8 公尺" (2.22.6 clamped behind to 0).</summary>
        internal static string Where(float along) => along < 0f ? $"砲口後 {Metres(-along)} 公尺" : $"砲口前 {Metres(along)} 公尺";

        /// <summary>
        /// 2.22.6.1 H5: a lane of a real turret of ours for the live self-check (<see cref="Lane.HoldsCapsule"/> on shapes
        /// placed round its pivot and muzzle): of the scanned turrets whose round leaves more than <paramref name="minLead"/>
        /// px ahead of the pivot, the shortest barrel; null with muzzlefrom off or none.
        /// </summary>
        internal static Lane CheckLane(float minLead)
        {
            if (!Fixes.MuzzleFrom.On) { return null; }
            Lane best = null;
            foreach (var gun in turrets)
            {
                if (gun?.Item == null || gun.Item.Removed) { continue; }
                var lane = Build(gun, null, 2000f, 0f);
                if (lane.Lead > minLead && (best == null || lane.Lead < best.Lead)) { best = lane; }
            }
            return best;
        }

        /// <summary>
        /// Half a round's collider across its flight and along it (px): from its &lt;Body&gt; (radius, or the short side of width × height, as
        /// it flies along its long side), times the item's scale; 0 for a hitscan round or one without a body.
        /// </summary>
        private static (float Across, float Along) ColliderHalf(ItemPrefab round)
        {
            var root = round.ConfigElement?.Element;
            if (root == null) { return default; }
            foreach (var e in root.Elements())
            {
                if (e.Name.LocalName.Equals("Projectile", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("hitscan", StringComparison.OrdinalIgnoreCase))?.Value, "true", StringComparison.OrdinalIgnoreCase))
                {
                    return default;
                }
            }
            var body = root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Body", StringComparison.OrdinalIgnoreCase));
            if (body == null) { return default; }
            float radius = Attr(body, "radius"), width = Attr(body, "width"), height = Attr(body, "height"), scale = round.Scale > 0f ? round.Scale : 1f;
            float half = radius > 0f ? radius : (width > 0f && height > 0f ? Math.Min(width, height) / 2f : Math.Max(width, height) / 2f);
            return (half * scale, (Math.Max(width, height) / 2f + radius) * scale);
        }

        private static float Attr(System.Xml.Linq.XElement e, string name)
        {
            var a = e.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));
            return a != null && float.TryParse(a.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 0f;
        }
    }
}
