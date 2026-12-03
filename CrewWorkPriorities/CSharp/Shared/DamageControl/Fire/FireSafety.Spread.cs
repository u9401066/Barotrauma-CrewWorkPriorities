using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Fire safety: how far the flames will reach once they have grown, and where they reach into rooms vanilla doesn't
    /// count. A flame grows 20 px a second at full oxygen (FireSource.Update), within its room (LimitSize), and its reach
    /// grows with it (√width × 10, at most 250): three flames in a 600 px room set all of it ablaze within about 5
    /// seconds (live run 127), faster than a spot inside the room stays clear. Vanilla's hull safety counts only a room's
    /// own and its linked rooms' flames, so the crew walked through a room a big fire next door reaches into.
    /// </summary>
    internal static partial class FireSafety
    {
        /// <summary>Rooms next to a known fire that its flames reached into at the last refresh.</summary>
        private static readonly HashSet<Hull> reachedRooms = new HashSet<Hull>();

        /// <summary>
        /// Once a second, with the burning rooms the crew knows of: the rooms next to them that their flames reach into (and
        /// those they reached a second ago) are worked out afresh for every managed bot. Vanilla refreshes a room's safety
        /// only when someone sees it, so the way through one nobody had looked at stayed "safe" (<see cref="ReachedFire"/>).
        /// </summary>
        private static void MarkReached(List<Hull> burning)
        {
            var reached = new HashSet<Hull>();
            foreach (var hull in burning)
            {
                foreach (var gap in hull.ConnectedGaps)
                {
                    foreach (var entity in gap.linkedTo)
                    {
                        if (entity is Hull other && other != hull && !burning.Contains(other) && ReachedFire(other) > 0f) { reached.Add(other); }
                    }
                }
            }
            reachedRooms.UnionWith(reached);
            if (reachedRooms.Count > 0)
            {
                foreach (var c in Character.CharacterList)
                {
                    if (!Config.IsManagedBot(c) || c.AIController is not HumanAIController ai) { continue; }
                    foreach (var h in reachedRooms) { ai.AskToRecalculateHullSafety(h); }
                }
            }
            reachedRooms.Clear();
            reachedRooms.UnionWith(reached);
        }

        /// <summary>
        /// A flame's body (world X) after <paramref name="seconds"/> more of vanilla's growth (FireSource.Update): the left
        /// edge moves 10 × g px a second and the width grows 20 × g (g: <see cref="Growth"/>, none below 10 % oxygen), so the
        /// right edge moves 10 × g, or 20 × g once the left one is at the wall; neither passes the room's walls
        /// (LimitSize). Checked by cwp:selftest.
        /// </summary>
        internal static (float Left, float Right) Grown(float x, float width, float wallLeft, float wallRight, float growth, float seconds)
        {
            float g = Math.Max(0f, growth) * SideGrowth * Math.Max(0f, seconds);
            float left = Math.Max(wallLeft, x - g);
            float right = Math.Min(wallRight, left + Math.Max(0f, width) + 2f * g);
            return (left, Math.Max(left, right));
        }

        private static (float Left, float Right) Grown(FireSource f, float seconds) =>
            f.Hull == null ? (f.WorldPosition.X, f.WorldPosition.X + f.Size.X)
                : Grown(f.WorldPosition.X, f.Size.X, f.Hull.WorldRect.X, f.Hull.WorldRect.Right, Growth(f.Hull.OxygenPercentage), seconds);

        /// <summary>Vanilla's reach on each side of a flame this wide (FireSource.DamageRange).</summary>
        internal static float DamageRange(float width) => Math.Min((float)Math.Sqrt(Math.Max(0f, width)) * 10f, FireSource.MaxDamageRange);

        /// <summary>The zones (as <see cref="Zones"/> gives them) once the flames have grown <paramref name="seconds"/> more.</summary>
        private static void Later(List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> now, float margin, float seconds,
            List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> later)
        {
            later.Clear();
            foreach (var z in now)
            {
                var (l, r) = Grown(z.Fire, seconds);
                float reach = DamageRange(r - l) + margin;
                later.Add((l - reach, r + reach, l, r, z.Fire));
            }
            later.Sort((a, b) => a.Lo.CompareTo(b.Lo));
        }

        /// <summary>
        /// The flames of these rooms as zones (as <see cref="Zones"/> gives them) once they have grown <paramref name="seconds"/>
        /// more: the way out of a blast through them is judged by the flames the bot meets when it gets there, not those of
        /// now (live run 128: 199 px when a bot set off, 315 px six seconds later).
        /// </summary>
        internal static void ZonesLater(List<Hull> rooms, float margin, float seconds, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> zones)
        {
            Zones(rooms, margin, zones);
            if (seconds <= 0f) { return; }
            var now = new List<(float Lo, float Hi, float Left, float Right, FireSource Fire)>(zones);
            Later(now, margin, seconds, zones);
        }

        /// <summary>The burn per second (whole body, before what the bot wears) of the flames reaching this point once they have grown that long.</summary>
        internal static float BurnLater(Vector2 world, Submarine sub, float seconds)
        {
            float burn = 0f;
            foreach (var f in Fires())
            {
                if (f.Hull == null || f.Submarine != sub) { continue; }
                var (l, r) = Grown(f, seconds);
                float w = r - l, reach = DamageRange(w);
                if (world.X >= l - reach && world.X <= r + reach && Math.Abs(world.Y - f.WorldPosition.Y) <= Math.Max(f.Hull.WorldRect.Height, MathHelper.Clamp(w * 3f, 50f, 400f))) { burn += FlameBurn(w); }
            }
            return burn;
        }

        /// <summary><paramref name="x"/> lies in the reach (widened by <paramref name="margin"/>) of one of these flames once they have grown that long.</summary>
        private static bool InZoneLater(float x, List<(float Lo, float Hi, float Left, float Right, FireSource Fire)> now, float margin, float seconds)
        {
            foreach (var z in now)
            {
                var (l, r) = Grown(z.Fire, seconds);
                float reach = DamageRange(r - l) + margin;
                if (x >= l - reach && x <= r + reach) { return true; }
            }
            return false;
        }

        /// <summary>
        /// Someone at this point would be burned once the flames have grown <paramref name="seconds"/> more, by vanilla's two
        /// tests (<see cref="InDanger"/>) on the grown flames, a shut door counted as open (the bot opens it on its way).
        /// </summary>
        internal static bool InReachLater(Vector2 world, Hull hull, float margin, float seconds)
        {
            foreach (var f in Fires())
            {
                if (f.Hull == null || (hull != null && f.Submarine != hull.Submarine)) { continue; }
                var (l, r) = Grown(f, seconds);
                float w = r - l, reach = DamageRange(w) + margin, height = MathHelper.Clamp(w * 3f, 50f, 400f);
                if (world.X < l - reach || world.X > r + reach) { continue; }
                if (world.Y < f.WorldPosition.Y - f.Size.Y || world.Y > Math.Max(f.Hull.WorldRect.Y, f.WorldPosition.Y + height)) { continue; }
                if (hull == null || hull == f.Hull) { return true; }
                float limit = w + reach + height;
                if (f.Hull.GetApproximateDistance(f.WorldPosition, world, hull, limit, 1f, 0.75f) <= limit) { return true; }
            }
            return false;
        }

        /// <summary>
        /// The fire weight vanilla's hull safety would give this room for the flames of other rooms that reach into it
        /// (through an open door or hatch, by vanilla's two tests on the nearest point of the room): 0.5 each plus the
        /// share of the room's width in its reach, as HumanAIController.CalculateHullSafety weighs a room's own flames.
        /// Its own and its linked rooms' flames are left out (vanilla counts those). 0: none reaches in.
        /// </summary>
        internal static float ReachedFire(Hull hull)
        {
            if (hull == null) { return 0f; }
            float value = 0f, bottom = hull.WorldRect.Y - hull.WorldRect.Height, top = hull.WorldRect.Y;
            foreach (var f in Fires())
            {
                if (f.Hull == null || f.Hull == hull || f.Submarine != hull.Submarine || hull.linkedTo.Contains(f.Hull)) { continue; }
                float lo = Math.Max(hull.WorldRect.X, f.WorldPosition.X - f.DamageRange), hi = Math.Min(hull.WorldRect.Right, f.WorldPosition.X + f.Size.X + f.DamageRange);
                if (hi <= lo) { continue; }
                float bandLow = f.WorldPosition.Y - f.Size.Y, bandHigh = Math.Max(f.Hull.WorldRect.Y, f.WorldPosition.Y + f.FlameHeight);
                if (top < bandLow || bottom > bandHigh) { continue; }
                var point = new Vector2(MathHelper.Clamp(f.WorldPosition.X + f.Size.X / 2f, lo, hi), MathHelper.Clamp(f.WorldPosition.Y, bottom + 1f, top - 1f));
                if (!Reaches(f, point, hull, 0f)) { continue; }
                value += 0.5f + (hi - lo) / Math.Max(1f, hull.WorldRect.Width);
            }
            return value;
        }

        /// <summary>
        /// The bot is heading for a spot in this room out of the flames' reach: its go-to's target (a patient, a door's
        /// button, a leak, an item), the patient it treats, or the item its order has it run. Such a room counts the flames
        /// next door only on the way through (<see cref="HullSafetyPostfix"/>): vanilla's go-to gives up on an unsafe target
        /// room within 3 s for a bot without orders, and an order to run something there got priority 0, so the medic's way
        /// to a patient next to a fire, shutting a fire in from the room outside it and repairs there failed (2.18.0 review).
        /// </summary>
        internal static bool HeadsFor(HumanAIController ai, Hull hull)
        {
            var manager = ai.ObjectiveManager;
            ISpatialEntity target = null;
            if (manager.GetActiveObjective() is AIObjectiveGoTo goTo && goTo.Target != null && goTo.GetTargetHull() == hull) { target = goTo.Target; }
            else if (MedicDuty.RescueTarget(ai) is Character patient && patient.CurrentHull == hull) { target = patient; }
            else if (manager.CurrentOrder is AIObjectiveOperateItem op && op.GetTarget()?.Item is Item item && item.CurrentHull == hull) { target = item; }
            return target != null && !InDanger(target.WorldPosition, 0f, hull);
        }

        /// <summary>
        /// The patient's room is unsafe for this bot only because flames next door reach into it (vanilla's own rule says
        /// it is safe), and the patient is out of them: first aid still goes there (2.18.0 review: the medic refused).
        /// </summary>
        internal static bool SafeButForReach(HumanAIController ai, Character patient)
        {
            var hull = patient?.CurrentHull;
            if (!On || ai == null || hull == null || !ai.UnsafeHulls.Contains(hull) || Exposed(patient) || ReachedFire(hull) <= 0f) { return false; }
            var c = ai.Character;
            return HumanAIController.CalculateHullSafety(hull, null, c, ignoreOxygen: HumanAIController.HasDivingGear(c)) > UnsafeSafety;
        }
    }
}
