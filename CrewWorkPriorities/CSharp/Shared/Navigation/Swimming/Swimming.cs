using Barotrauma;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Smoother swimming for managed bots inside a flooded sub. Vanilla steers at one floor waypoint at a time and only
    /// counts it as reached within about a body length, never skipping nodes indoors; a swimming bot carries momentum,
    /// overshoots, and turning back toward a node behind it nearly stops it (swim force drops to a crawl while it faces
    /// away), so bots dip to every floor node, circle and stall. Here a node already swum past counts as reached, a clear
    /// straight line to a later node in the same submerged room cuts the corner, and near a node the heading blends toward
    /// the next one. Wading at chest height no longer flips between swimming and walking every half second either.
    /// </summary>
    internal static class Swimming
    {
        internal static Module Register() => new Module("游泳")
        {
            Reset = Reset,
            Sections = new[] { new SettingsSection("Swimming", Settings.Load) },
            Patches = p =>
            {
                // Passed-node advance, line-of-sight shortcuts, turn blending, swim/walk hysteresis.
                p.Patch(typeof(IndoorsSteeringManager), "GetDiffAndAdvance", typeof(Swimming), prefix: nameof(AdvancePrefix), postfix: nameof(BlendPostfix));
                p.Patch(typeof(Ragdoll), nameof(Ragdoll.UpdateRagdoll), typeof(Swimming), prefix: nameof(RagdollPrefix), postfix: nameof(RagdollPostfix));
            }
        };

        /// <summary>&lt;Swimming&gt;: smoother swimming for managed bots (passed nodes, shortcuts, turn blending, swim/walk hysteresis).</summary>
        internal static class Settings
        {
            public static bool Enabled = true;

            public static void Load(SectionReader r) => Enabled = r.Bool("enabled", true);
        }

        /// <summary>A node behind the bot counts as passed within this distance (display units).</summary>
        private const float PassRadius = 250f;
        /// <summary>Heading starts turning toward the next node within this distance of the current one.</summary>
        private const float BlendRadius = 160f;
        private const float MaxBlend = 0.7f;
        private const double LookInterval = 0.5;
        private const int LookAhead = 4;
        private const float MaxShortcut = 800f;
        /// <summary>Nodes this far below the water surface count as swimmable.</summary>
        private const float SurfaceMargin = 40f;
        /// <summary>Keep swimming until the water is shallower than this share of head height (vanilla starts at 0.8).</summary>
        private const float KeepSwimDepth = 0.6f;

        private static readonly Dictionary<Character, double> nextLook = new Dictionary<Character, double>();
        private static bool broken;

        public static void Reset() => nextLook.Clear();

        private static bool Applies(Character c) =>
            !broken && Settings.Enabled && Config.Enabled && c != null && c.AnimController != null && c.AnimController.InWater &&
            !c.IsClimbing && c.CurrentHull != null && Config.IsAuthority && Config.IsManagedBot(c);

        private static bool Open(WayPoint node) => node.ConnectedDoor == null || node.ConnectedDoor.CanBeTraversed;

        private static void Fail(string where, Exception e)
        {
            broken = true;
            ModLog.Error($"{where}（游泳修正已停用）", e);
        }

        public static void AdvancePrefix(Character ___character, SteeringPath ___currentPath)
        {
            try
            {
                var path = ___currentPath;
                if (path == null || path.Unreachable || path.Finished || !Applies(___character)) { return; }
                var hull = ___character.CurrentHull;
                var node = path.CurrentNode;
                var next = path.NextNode;
                if (node == null || next == null) { return; }
                if (Passed(___character, hull, node, next)) { path.SkipToNextNode(); }

                double now = Timing.TotalTime;
                if (nextLook.TryGetValue(___character, out double due) && now < due) { return; }
                if (nextLook.Count > 256) { nextLook.Clear(); }
                nextLook[___character] = now + LookInterval;
                Shortcut(___character, hull, path);
            }
            catch (Exception e) { Fail("SwimAdvance", e); }
        }

        /// <summary>Swum past the current node toward the next one, both in this room.</summary>
        private static bool Passed(Character c, Hull hull, WayPoint node, WayPoint next)
        {
            if (node.CurrentHull != hull || next.CurrentHull != hull || !Open(node)) { return false; }
            Vector2 a = node.WorldPosition;
            Vector2 p = c.WorldPosition;
            if (Vector2.DistanceSquared(p, a) > PassRadius * PassRadius) { return false; }
            return Vector2.Dot(p - a, next.WorldPosition - a) > 0f;
        }

        /// <summary>Head under water: go straight for the farthest visible node in the same submerged room.</summary>
        private static void Shortcut(Character c, Hull hull, SteeringPath path)
        {
            if (!c.AnimController.HeadInWater) { return; }
            var nodes = path.Nodes;
            int from = path.CurrentIndex;
            if (from < 0 || from >= nodes.Count) { return; }
            float surface = hull.WorldSurface - SurfaceMargin;
            int last = from;
            for (int i = from; i < nodes.Count && i <= from + LookAhead; i++)
            {
                var n = nodes[i];
                if (n.CurrentHull != hull || !Open(n) || n.WorldPosition.Y > surface) { break; }
                if (Vector2.DistanceSquared(c.WorldPosition, n.WorldPosition) > MaxShortcut * MaxShortcut) { break; }
                last = i;
            }
            for (int i = last; i > from; i--)
            {
                if (c.CanSeeTarget(nodes[i])) { path.SkipToNode(i); return; }
            }
        }

        /// <summary>Near the current node, aim partly at the next one so the bot curves through instead of stopping.</summary>
        public static void BlendPostfix(Character ___character, SteeringPath ___currentPath, ref Vector2 __result)
        {
            try
            {
                if (__result == Vector2.Zero) { return; }
                var path = ___currentPath;
                if (path == null || path.Unreachable || path.Finished || !Applies(___character)) { return; }
                var hull = ___character.CurrentHull;
                var node = path.CurrentNode;
                var next = path.NextNode;
                if (node == null || next == null || node.CurrentHull != hull || next.CurrentHull != hull || !Open(node)) { return; }
                Vector2 p = ___character.WorldPosition;
                Vector2 toNode = node.WorldPosition - p;
                Vector2 toNext = next.WorldPosition - p;
                float d = toNode.Length();
                if (d >= BlendRadius || d < 1f || toNext.LengthSquared() < 1f) { return; }
                float t = MaxBlend * (1f - d / BlendRadius);
                Vector2 dir = Vector2.Normalize(toNode) * (1f - t) + Vector2.Normalize(toNext) * t;
                if (dir.LengthSquared() < 0.0001f) { return; }
                __result = ConvertUnits.ToSimUnits(Vector2.Normalize(dir) * d);
            }
            catch (Exception e) { Fail("SwimBlend", e); }
        }

        public static void RagdollPrefix(bool ___inWater, out bool __state) => __state = ___inWater;

        /// <summary>Was swimming and the water is still deeper than <see cref="KeepSwimDepth"/> of head height: keep swimming.</summary>
        public static void RagdollPostfix(Ragdoll __instance, bool __state, ref bool ___inWater, Hull ___currentHull, float ___floorY)
        {
            if (!__state || ___inWater || ___currentHull == null || broken || !Settings.Enabled || __instance.forceStanding) { return; }
            try
            {
                // Clients run the same rule for crew bots so their animation matches the server's.
                var c = __instance.Character;
                if (c == null || c.IsDead || c.IsPlayer || c.IsClimbing || !Config.Enabled || c.AIController is not HumanAIController || !c.IsOnPlayerTeam) { return; }
                var collider = __instance.Collider;
                if (collider == null) { return; }
                float surface = ConvertUnits.ToSimUnits(___currentHull.Surface);
                if (collider.SimPosition.Y >= surface) { return; }
                float head = __instance.HeadPosition ?? __instance.TorsoPosition ?? collider.GetMaxExtent() * 0.5f;
                if (surface - ___floorY > head * KeepSwimDepth) { ___inWater = true; }
            }
            catch (Exception e) { Fail("SwimDepth", e); }
        }
    }
}
