using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The lead threat (2.20.7): of every hostile the crew knows about (sonar, the sub's sonar the player uses, periscopes,
    /// crew outside, heard) the one with the most weight per second until it reaches the hull, at any distance. The watch
    /// turns by its bearing; the old distance-weighted score (MinFacing 0.25) left a crawler first seen at 90-105 m on
    /// sonar unanswered until it was 40-80 m out. The lead keeps its place until another clearly outranks it (LeadSwitch)
    /// or charges in (ChargeTime), so two similar threats don't swap it every update. Which turret covers it is vanilla's
    /// own arc test at the position it will have when the gunner gets there.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>A hostile closing slower than this (px/s, 1 m/s) counts as closing at it: drifting ones still rank by distance.</summary>
        internal const float MinClosing = 100f;
        /// <summary>Predict no farther ahead than this (s): a walk across the sub, not a guess about the whole fight.</summary>
        private const float MaxLookAhead = 30f;
        /// <summary>Another hostile takes the lead only with this many times the current lead's score, or when it reaches the hull within ChargeTime seconds.</summary>
        private const float LeadSwitch = 1.3f, ChargeTime = 5f;

        /// <summary>The lead threat this update (null: nothing known out there).</summary>
        private static ref Character lead => ref Mine.lead;
        /// <summary>Its velocity relative to the sub (px/s) and seconds until it reaches the hull.</summary>
        private static ref Vector2 leadVelocity => ref Mine.leadVelocity;
        private static ref float leadArrival => ref Mine.leadArrival;
        /// <summary>Where the crew knows the lead threat is this update (its position, or where it was last seen, 6b).</summary>
        private static ref Vector2 leadPos => ref Mine.leadPos;
        private static ref bool leadBig => ref Mine.leadBig;
        /// <summary>When a lead threat was last seen fresh (within the contact memory; a tracked one out of sight doesn't count).</summary>
        private static ref double lastLead => ref Mine.lastLead;
        /// <summary>
        /// The lead threat was seen within the contact memory (15 s; always with awareness off). A tracked lead out of sight
        /// (6b) only says where to look: it raises no alarm, pulls no second gunner and keeps no watch at battle value.
        /// </summary>
        private static ref bool leadFresh => ref Mine.leadFresh;

        /// <summary>A lead threat seen fresh this update (<see cref="leadFresh"/>): what alarms, drafts and the battle watch go by.</summary>
        private static bool FreshLead => lead != null && leadFresh;

        private static void ResetLead()
        {
            lead = null;
            leadFresh = false;
            leadVelocity = Vector2.Zero;
            leadArrival = 0f;
            leadPos = Vector2.Zero;
            leadBig = false;
            lastLead = double.NegativeInfinity;
        }

        /// <summary>How much a hostile counts: combat strength / 100 (0.5..20) times its turret priority (at most 3).</summary>
        private static float Weight(Character enemy)
        {
            float strength = enemy.Params.AI?.CombatStrength ?? enemy.MaxVitality;
            return MathHelper.Clamp(strength / 100f, 0.5f, 20f) * Math.Min(enemy.AITurretPriority, 3f);
        }

        /// <summary>Picks the lead threat of this update.</summary>
        private static void FindLead(Submarine mainSub, double now)
        {
            var previous = lead;
            lead = null;
            leadFresh = false;
            leadVelocity = Vector2.Zero;
            leadArrival = 0f;
            leadPos = Vector2.Zero;
            leadBig = false;
            if (guns.Count == 0) { return; }
            bool aware = Awareness.Enabled;
            Vector2 subVelocity = ConvertUnits.ToDisplayUnits(mainSub.Velocity);
            float best = 0f, kept = 0f, keptArrival = 0f;
            Vector2 keptVelocity = Vector2.Zero;
            bool stillKnown = false;
            Vector2 keptPos = Vector2.Zero;
            foreach (var enemy in Character.CharacterList)
            {
                if (!Outside(enemy)) { continue; }
                // 2.21.1 (6b): a contact within the track horizon leads where to look, from where it was last seen and with
                // no known velocity once it is out of sight (Tracked is Known with the track fix off).
                if (aware ? !Tracked(enemy, now) : Vector2.Distance(enemy.WorldPosition, mainSub.WorldPosition) > Sonar.DefaultSonarRange) { continue; }
                float score = Urgency(enemy, mainSub, subVelocity, aware && !Known(enemy, now), now, out Vector2 pos, out Vector2 velocity, out float arrival);
                if (enemy == previous) { (stillKnown, kept, keptVelocity, keptArrival, keptPos) = (true, score, velocity, arrival, pos); }
                if (score <= best) { continue; }
                best = score;
                lead = enemy;
                leadVelocity = velocity;
                leadArrival = arrival;
                leadPos = pos;
            }
            // Hysteresis: the last lead stays unless another clearly outranks it or is about to reach the hull. Two
            // similar threats on opposite sides swapped the lead every update and turned the watch round in the corridor.
            if (stillKnown && lead != previous && best <= kept * LeadSwitch && leadArrival >= ChargeTime)
            {
                lead = previous;
                leadVelocity = keptVelocity;
                leadArrival = keptArrival;
                leadPos = keptPos;
            }
            if (lead == null) { return; }
            leadBig = IsBoss(lead);
            leadFresh = !aware || Known(lead, now);
            if (leadFresh) { lastLead = now; }
            NoteStaleLead(mainSub, now);
        }

        /// <summary>
        /// How much a hostile presses: its weight per second until it reaches the hull. Out of sight (<paramref name="stale"/>) from
        /// where it was last seen, with no known velocity.
        /// </summary>
        private static float Urgency(Character enemy, Submarine mainSub, Vector2 subVelocity, bool stale, double now, out Vector2 pos, out Vector2 velocity, out float arrival)
        {
            pos = stale ? PosOf(enemy, now) : enemy.WorldPosition;
            velocity = stale ? Vector2.Zero : ConvertUnits.ToDisplayUnits(enemy.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero) - subVelocity;
            if (!MathUtils.IsValid(velocity)) { velocity = Vector2.Zero; }
            arrival = Arrival(Gap(pos, mainSub), pos - mainSub.WorldPosition, velocity);
            return Weight(enemy) / Math.Max(arrival, 1f);
        }

        /// <summary>
        /// Seconds until a hostile <paramref name="gap"/> px from the hull, at <paramref name="offset"/> from the sub's centre
        /// and moving at <paramref name="velocity"/> relative to it, reaches the hull (closing at least <see cref="MinClosing"/>).
        /// </summary>
        internal static float Arrival(float gap, Vector2 offset, Vector2 velocity)
        {
            float dist = offset.Length();
            float closing = dist > 1f ? -Vector2.Dot(velocity, offset / dist) : 0f;
            return Math.Max(gap, 0f) / Math.Max(closing, MinClosing);
        }

        /// <summary>Distance (px) from a point to the sub's bounding box (0 inside it).</summary>
        internal static float Gap(Vector2 point, Submarine sub)
        {
            var b = sub.Borders;
            float left = sub.WorldPosition.X + b.X, top = sub.WorldPosition.Y + b.Y;
            float dx = Math.Max(Math.Max(left - point.X, point.X - (left + b.Width)), 0f);
            float dy = Math.Max(Math.Max((top - b.Height) - point.Y, point.Y - top), 0f);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Where the lead threat will be in <paramref name="seconds"/> (never past its arrival, at most <see cref="MaxLookAhead"/>):
        /// the point a gunner walking that long has to aim at.
        /// </summary>
        internal static Vector2 Predict(Vector2 position, Vector2 velocity, float seconds, float arrival) =>
            position + velocity * MathHelper.Clamp(Math.Min(seconds, arrival), 0f, MaxLookAhead);

        /// <summary>
        /// The turret can aim at the lead threat once someone has walked there for <paramref name="seconds"/>: vanilla's
        /// <see cref="Turret.IsWithinAimingRadius(Vector2)"/> on its predicted centre, or for a
        /// boss on any of its limbs moved the same way. False when nothing is known.
        /// </summary>
        private static bool CoversLead(Gun g, float seconds)
        {
            if (lead == null || g?.Turret == null || g.Item.Removed) { return false; }
            if (!leadBig) { return CoversFor(g, leadPos, leadVelocity, seconds, leadArrival); }
            return CoversAt(g, lead, leadBig, leadPos - lead.WorldPosition + Predict(Vector2.Zero, leadVelocity, seconds, leadArrival));
        }

        /// <summary>
        /// The turret can aim at a hostile at <paramref name="position"/> moving at <paramref name="velocity"/> (px/s,
        /// relative to the sub) once a gunner has walked <paramref name="seconds"/>: vanilla's arc test on the predicted point.
        /// The one test the watch, its second gunner and the posts use; the smoke check holds it against the rotation limits.
        /// </summary>
        internal static bool CoversFor(Gun g, Vector2 position, Vector2 velocity, float seconds, float arrival) =>
            g.Turret.IsWithinAimingRadius(Predict(position, velocity, seconds, arrival));

        /// <summary>The turret's own arc test on <paramref name="enemy"/> moved by <paramref name="shift"/> (for a boss: any limb).</summary>
        internal static bool CoversAt(Gun g, Character enemy, bool big, Vector2 shift)
        {
            if (!big || enemy.AnimController?.Limbs == null) { return g.Turret.IsWithinAimingRadius(enemy.WorldPosition + shift); }
            foreach (var limb in enemy.AnimController.Limbs)
            {
                if (limb == null || limb.IsSevered || limb.Removed) { continue; }
                if (g.Turret.IsWithinAimingRadius(limb.WorldPosition + shift)) { return true; }
            }
            return false;
        }

        /// <summary>Walking seconds for a bot to a turret's controls (ladders count double, as for <see cref="Distance"/>).</summary>
        private static float Walk(Character bot, Gun g) => Distance(bot, g.Controller.Item) / WalkSpeed;

        /// <summary>The lead threat for a log line, e.g. "海蛇 方位 上方 92 公尺".</summary>
        private static string LeadText(Submarine mainSub) =>
            lead == null ? "沒有已知敵蹤" : $"{lead.DisplayName} 方位 {Where(lead, mainSub)}";

        /// <summary>For the smoke check: the lead threat now (null: none known).</summary>
        internal static Character Lead => lead;
    }
}
