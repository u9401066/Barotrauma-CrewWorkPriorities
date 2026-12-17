using Barotrauma;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: where to spray from (the reactor's controls in the flames: FireSafety.Reactor.cs). Vanilla measures the distance to a
    /// fire's left edge (a bot coming from the right walks into it), stops to spray wherever it is once in reach (also
    /// inside the flames) and only ever aims at the first fire of the room.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>
        /// A spot to spray this room's fire from: on the floor around it, outside every flame's reach by the standoff,
        /// within the extinguisher's reach of the target flame, and with a way off the floor from there (an opening to a
        /// room without fire, not a wall) that the fire takes the escape margin to reach; nearest to the bot without
        /// walking through a flame. Without one, a spot as far out as the floor allows if the burns while putting it
        /// out are affordable (<paramref name="budget"/>: seconds allowed in the flames for it). Not in a compartment being
        /// shut in other than this room's own (<see cref="ShutSpans"/>), unless there is no other spot. The floor is the
        /// fire's room and the rooms on its level as far back as the spray reaches (<see cref="SprayFloor"/>).
        /// </summary>
        internal static bool Stand(Character c, Hull hull, out float x, out float budget) => Stand(c, hull, new List<Hull>(), out x, out budget, out _);

        private static bool Stand(Character c, Hull hull, List<Hull> strip, out float x, out float budget, out FireSource target)
        {
            x = float.NaN;
            budget = 0f;
            target = null;
            var flames = Flames(hull);
            float range = RangeOf(c) * Reach;
            SprayFloor(hull, strip, range, out float left, out float right);
            if (flames.Count == 0) { return true; }
            var zones = new List<(float, float, float, float, FireSource)>();
            var exits = new List<float>();
            Zones(strip, Settings.Standoff, zones);
            Exits(strip, exits, MinGap(c));
            float spread = SideGrowth * Math.Max(0.1f, Growth(hull.OxygenPercentage));
            bool onFloor = c.CurrentHull != null && strip.Contains(c.CurrentHull) && !c.IsClimbing;
            float from = MathHelper.Clamp(c.WorldPosition.X, left, right);
            target = Target(flames, from, out var patient);
            var shut = ShutSpans(strip, hull);
            float best = float.NaN, bestScore = float.MaxValue;
            for (int pass = shut.Count > 0 ? 0 : 1; pass < 2 && float.IsNaN(best); pass++)
            {
                for (float p = left + WallGap; p <= right - WallGap; p += ScanStep)
                {
                    if (InZone(p, zones) || (pass == 0 && shut.Any(s => p >= s.Lo && p <= s.Hi))) { continue; }
                    float edge = p < target.WorldPosition.X ? target.WorldPosition.X : target.WorldPosition.X + target.Size.X;
                    if (Math.Abs(p - edge) > range) { continue; }
                    if (!SafeExit(p, edge, target.DamageRange, spread, exits, zones)) { continue; }
                    if (onFloor && !Passable(from, p, zones)) { continue; }
                    // Someone down in the flames: spray from their side, the flames around them go first.
                    float score = Math.Abs(p - from) + (patient != null && Math.Sign(p - edge) != Math.Sign(patient.WorldPosition.X - edge) ? 2000f : 0f);
                    if (score >= bestScore) { continue; }
                    best = p;
                    bestScore = score;
                }
            }
            if (!float.IsNaN(best))
            {
                x = best;
                return true;
            }
            var stock = Extinguishing();
            float width = flames.Sum(f => f.Size.X);
            float speed = c.AnimController.GetCurrentSpeed(useMaxSpeed: true);
            float tOut = SecondsOut(target.DamageRange, speed);
            float floor = Math.Max(Settings.FightVitality, 30f) / 100f * c.MaxVitality;
            float amount = stock.Amount > 0f ? stock.Amount : 60f;
            if (!ExposureBudget(width, flames.Count, hull.OxygenPercentage, amount, 1, BurnFactor(c), tOut - ReactTime, tOut, VitalityPerBurn(c), c.Vitality, floor)) { return false; }
            int side = from < target.WorldPosition.X + target.Size.X / 2f ? -1 : 1;
            float near = side < 0 ? target.WorldPosition.X : target.WorldPosition.X + target.Size.X;
            x = MathHelper.Clamp(near + side * Math.Min(range, target.DamageRange + Settings.Standoff), left + WallGap, right - WallGap);
            budget = tOut * 2f + width / Math.Max(1f, amount - 2f * SideGrowth * Growth(hull.OxygenPercentage));
            return true;
        }

        /// <summary>
        /// The floor a fire is sprayed from: <see cref="Strip"/> (the room and those next to it on its level through open
        /// doors) carried on the same way while the next room still lies within the spray's <paramref name="range"/> of the
        /// fire's room. A wide fire's reach and the standoff (up to 310 px) covered all of a short room next door, and
        /// nobody looked one room further back, where an extinguisher (500 px) still reaches the flames' edge: live run
        /// 135, a 610 px fire in K-01's engine bay, "沒有安全的站位" for everyone and the fire never fought.
        /// </summary>
        private static void SprayFloor(Hull hull, List<Hull> rooms, float range, out float left, out float right)
        {
            Strip(hull, rooms, out left, out right);
            float floor = hull.WorldRect.Y - hull.WorldRect.Height, lo = hull.WorldRect.X - range, hi = hull.WorldRect.Right + range;
            for (int i = 1; i < rooms.Count; i++)
            {
                foreach (var gap in rooms[i].ConnectedGaps)
                {
                    if (gap == null || !gap.IsHorizontal || !gap.IsRoomToRoom || gap.Open <= 0f) { continue; }
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is not Hull other || rooms.Contains(other) || Math.Abs(other.WorldRect.Y - other.WorldRect.Height - floor) > SameLevel) { continue; }
                        if (other.WorldRect.Right < lo || other.WorldRect.X > hi) { continue; }
                        rooms.Add(other);
                        left = Math.Min(left, other.WorldRect.X);
                        right = Math.Max(right, other.WorldRect.Right);
                    }
                }
            }
        }

        private static List<FireSource> Flames(Hull hull) => hull.FireSources.Where(f => f != null && !f.Removed && f.Size.X > 0f).ToList();

        /// <summary>A way off the floor reachable from <paramref name="p"/> that the fire's edge takes the escape margin to reach as it grows.</summary>
        private static bool SafeExit(float p, float edge, float reach, float spread, List<float> exits, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            foreach (float e in exits)
            {
                if (InZone(e, zones) || !Passable(p, e, zones)) { continue; }
                if ((Math.Abs(e - edge) - reach) / spread >= Settings.EscapeMargin) { return true; }
            }
            return false;
        }

        /// <summary>A fire-fighter's spray spot, its floor and its target flame, worked out four times a second (Act runs every frame).</summary>
        private sealed class Spot
        {
            public double At = double.NegativeInfinity;
            public Hull Hull;
            public bool Ok;
            public float X, Budget;
            public FireSource Target;
            public readonly List<Hull> Strip = new List<Hull>();
        }

        private static readonly Dictionary<Character, Spot> spots = new Dictionary<Character, Spot>();

        /// <summary>The flame around someone who is down first, else the one whose edge is nearest.</summary>
        private static FireSource Target(List<FireSource> flames, float from, out Character patient)
        {
            patient = null;
            foreach (var f in flames)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (!c.IsIncapacitated || c.IsDead || c.CurrentHull == null || !Sides.IsCrew(c)) { continue; }
                    if (!Burns(f, c)) { continue; }
                    patient = c;
                    return f;
                }
            }
            return flames.OrderBy(f => Math.Abs(NearestEdge(f, from) - from)).First();
        }

        private static float NearestEdge(FireSource f, float from) => MathHelper.Clamp(from, f.WorldPosition.X, f.WorldPosition.X + f.Size.X);

        /// <summary>
        /// 2.22.2 M4 (SPEC-2.22.2 §4 M4): the postfix of the one AIObjectiveExtinguishFire.Act patch. FireFighting patched the
        /// method with this postfix of its own; it only tunes the extinguisher search and runs as before, after the original.
        /// </summary>
        public static void ExtinguishActPostfix(AIObjectiveExtinguishFire __instance) => FireFighting.ExtinguishActPostfix(__instance);

        /// <summary>
        /// Managed bots with an extinguisher in hand, on the fire's floor: walk to the spray spot (back out if inside the
        /// flames' reach) and spray the nearest edge from there. Vanilla's go-to towards the left edge is removed first:
        /// it runs alongside Act (ConcurrentObjectives) and would take the bot into the fire.
        /// </summary>
        public static bool ExtinguishActPrefix(AIObjectiveExtinguishFire __instance, float deltaTime)
        {
            if (!On) { return true; }
            try
            {
                var c = __instance.character;
                var hull = __instance.targetHull;
                if (c?.CurrentHull == null || hull == null || c.IsClimbing || hull.FireSources.Count == 0 || !Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { return true; }
                var item = c.Inventory?.FindItemByTag(Tags.FireExtinguisher);
                if (item == null || item.Condition <= 0f || !c.HasEquippedItem(item) || item.GetComponent<RepairTool>() is not RepairTool tool) { return true; }
                double now = Timing.TotalTime;
                if (!spots.TryGetValue(c, out var spot)) { spots[c] = spot = new Spot(); }
                if (spot.Hull != hull || now - spot.At > 0.25 || spot.Target == null || spot.Target.Removed)
                {
                    spot.At = now;
                    spot.Hull = hull;
                    spot.Ok = Stand(c, hull, spot.Strip, out spot.X, out spot.Budget, out spot.Target);
                }
                // Still on the way (another floor, a ladder): vanilla takes it there.
                if (spot.Target == null || !spot.Strip.Contains(c.CurrentHull)) { return true; }
                if (!spot.Ok)
                {
                    // An order goes anyway (the escape still takes the bot out in time); otherwise not this bot's fire.
                    if (ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>()) { return true; }
                    Refused(c, hull, "沒有安全的站位");
                    __instance.Abandon = true;
                    return false;
                }
                // The budget in the flames assumes the fire shrinks: once measured not shrinking, a spot in the flames' reach is
                // given up (live run 128: 3.5 s in them; going in without the budget only got the bot pulled out and the
                // round restarted, 2.18.0 review). An order still goes, without the budget (the escape takes it out in time).
                if (spot.Budget > 0f && Holding(hull))
                {
                    if (ai.ObjectiveManager.HasOrder<AIObjectiveExtinguishFires>()) { spot.Budget = 0f; }
                    else
                    {
                        Refused(c, hull, InReachHeld);
                        __instance.Abandon = true;
                        return false;
                    }
                }
                if (spot.Budget > 0f) { Allow(c, spot.Budget); }
                if (__instance.gotoObjective != null) { __instance.RemoveSubObjective(ref __instance.gotoObjective); }
                float dx = spot.X - c.WorldPosition.X;
                bool walking = Math.Abs(dx) > Math.Min(tool.Range * 0.1f, Math.Max(15f, Settings.Standoff * 0.8f));
                if (walking) { ai.SteeringManager.SteeringManual(deltaTime, new Vector2(Math.Sign(dx), 0f)); }
                else { ai.SteeringManager.Reset(); }
                var target = spot.Target;
                float edge = NearestEdge(target, c.WorldPosition.X);
                if (Math.Abs(edge - c.WorldPosition.X) > tool.Range * 0.95f) { return false; }
                // Next door and the room out of sight: keep walking to the spot (vanilla's go-to would head for the fire's
                // left edge); once there, spray anyway (it carries through open doors), but it isn't counted as spraying.
                bool sees = c.CurrentHull == hull || c.CanSeeTarget(hull) || c.CanSeeTarget(target);
                if (!sees && walking) { return false; }
                // Aimed like vanilla, at the nearest edge instead of the first fire's left edge.
                var aim = new Vector2(edge, target.WorldPosition.Y - target.Size.Y / 2f);
                c.CursorPosition = ConvertUnits.ToDisplayUnits(Submarine.GetRelativeSimPositionFromWorldPosition(aim, c.Submarine, target.Submarine));
                if (item.body != null)
                {
                    c.CursorPosition += VectorExtensions.Forward(item.body.TransformedRotation + (float)Math.Sin(__instance.sinTime) / 2f, (aim - c.WorldPosition).Length() / 2f);
                }
                if (item.RequireAimToUse)
                {
                    c.SetInput(InputType.Aim, hit: false, held: true);
                    __instance.sinTime += deltaTime * 10f;
                }
                c.SetInput(!item.IsShootable ? InputType.Use : InputType.Shoot, hit: false, held: true);
                tool.Use(deltaTime, c);
                if (sees) { Sprayed(hull, c, c.WorldPosition.X, edge, tool.Range); }
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("ExtinguishFire.Act (standoff)", e);
                return true;
            }
        }
    }
}
