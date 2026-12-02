using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Smoke: a burning room fills with it, and every second part of the difference moves into each room next to it,
    /// all of it through an open door or a hole, a little past a closed door. Without a fire it clears slowly; water
    /// washes it out. Vanilla's smoke is only particles on the clients, so this is CWP's own.
    /// </summary>
    internal static partial class Senses
    {
        private static readonly Dictionary<Hull, float> smoke = new Dictionary<Hull, float>();
        private static readonly Dictionary<Hull, float> change = new Dictionary<Hull, float>();
        private static readonly List<Hull> rooms = new List<Hull>();
        private static double lastSmoke;

        /// <summary>How smoky a room is: 0 (none) to 1 (a room on fire).</summary>
        internal static float Smoke(Hull hull) => hull != null && smoke.TryGetValue(hull, out float s) ? s : 0f;

        /// <summary>The room next to <paramref name="hull"/> the smoke comes from (the smokiest one smoke can come through), or null.</summary>
        internal static Hull Upwind(Hull hull)
        {
            if (hull == null) { return null; }
            Hull best = null;
            float most = Smoke(hull);
            foreach (var gap in hull.ConnectedGaps)
            {
                if (gap == null || !gap.IsRoomToRoom || Math.Max(gap.Open, Settings.Leak) <= 0f) { continue; }
                var other = (gap.linkedTo[0] == hull ? gap.linkedTo[1] : gap.linkedTo[0]) as Hull;
                float s = Smoke(other);
                if (other != null && s > most)
                {
                    most = s;
                    best = other;
                }
            }
            return best;
        }

        private static void UpdateSmoke(double now)
        {
            float dt = (float)Math.Clamp(now - lastSmoke, 0.0, 2.0);
            lastSmoke = now;
            if (!Settings.Enabled || !Settings.Smell || Submarine.MainSub == null)
            {
                smoke.Clear();
                return;
            }
            if (dt <= 0f) { return; }
            foreach (var hull in Hull.HullList)
            {
                if (hull.FireSources.Count == 0 || !WorldState.IsCrewSub(hull.Submarine)) { continue; }
                // A small fire in a big room smokes it up less: 0.3 for a spark, 1 when it spans the room.
                float width = 0f;
                foreach (var fire in hull.FireSources) { width += fire.Size.X; }
                float source = 0.3f + 0.7f * Math.Clamp(width / Math.Max(hull.Rect.Width, 1f), 0f, 1f);
                if (Smoke(hull) < source) { smoke[hull] = source; }
            }
            if (smoke.Count == 0) { return; }
            change.Clear();
            foreach (var gap in Gap.GapList)
            {
                if (gap == null || !gap.IsRoomToRoom || gap.linkedTo[0] is not Hull a || gap.linkedTo[1] is not Hull b) { continue; }
                float sa = Smoke(a), sb = Smoke(b);
                if (sa <= 0f && sb <= 0f) { continue; }
                float open = Math.Max(Math.Clamp(gap.Open, 0f, 1f), Settings.Leak);
                // Never more than evens them out.
                float flow = Math.Clamp(Settings.Spread * open * dt, 0f, 0.5f) * (sa - sb);
                change[a] = (change.TryGetValue(a, out float ca) ? ca : 0f) - flow;
                change[b] = (change.TryGetValue(b, out float cb) ? cb : 0f) + flow;
            }
            foreach (var pair in change) { smoke[pair.Key] = Smoke(pair.Key) + pair.Value; }
            rooms.Clear();
            rooms.AddRange(smoke.Keys);
            foreach (var hull in rooms)
            {
                float s = smoke[hull];
                if (hull.FireSources.Count == 0) { s *= 1f - Math.Clamp(Settings.Clear * dt, 0f, 1f); }
                // Under water there is nothing to smell.
                if (hull.WaterPercentage > 90f) { s = 0f; }
                if (s < 0.002f || hull.Removed) { smoke.Remove(hull); }
                else { smoke[hull] = Math.Min(s, 1f); }
            }
        }
    }
}
