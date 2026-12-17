// 2.21.3 (R2, combat loadout): the hostile craft closing on us (T2) and the battle alarm (T3), for CombatGear's planner.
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
    /// 2.21.3 (feature B): a hostile crew's craft closing on us, from that craft's own velocity (a human inside it walks with
    /// its collider, so the lead threat's velocity is not the craft's, SPEC C7): another sub, not ours and not docked to us,
    /// carrying a hostile human the crew knows of (a contact by the rules the watch uses), and its arrival at our hull from
    /// the gap between the two bounding boxes over the closing speed (at least <see cref="MinClosing"/>; a craft closing slower
    /// than <see cref="RealClosing"/> and farther than <see cref="NearCraft"/> isn't closing at all). Also the battle
    /// alarm with a monster lead and its arrival, for the alarm trigger.
    /// </summary>
    internal static partial class Gunnery
    {
        /// <summary>A craft closing slower than this (px/s) isn't coming (2.21.3 review: a drifting attack sub kept T2 on for good).</summary>
        private const float RealClosing = 20f;
        /// <summary>A craft this close to our hull (px) counts whatever it does.</summary>
        private const float NearCraft = 1000f;

        /// <summary>
        /// The closest hostile craft closing on the main sub (null: none known), and <paramref name="eta"/>, seconds until it
        /// reaches our hull. Only crafts the crew knows about: one of its hostile humans is a contact within the track horizon
        /// (with awareness off: within sonar range). <paramref name="skip"/>: crafts left out (a cleared wreck, 2.22.2 review fix:
        /// one picked and then dropped by the caller hid a second hostile craft behind it).
        /// </summary>
        internal static Submarine HostileCraft(out float eta, Func<Submarine, bool> skip = null)
        {
            eta = float.PositiveInfinity;
            var main = Submarine.MainSub;
            if (main == null) { return null; }
            double now = Timing.TotalTime;
            Submarine best = null;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || sub == main || sub.Removed || WorldState.IsCrewSub(sub) || sub.IsConnectedTo(main) || HomeScope.IsHome(sub)) { continue; }
                if (!CarriesKnownHostile(sub, main, now) || (skip != null && skip(sub))) { continue; }
                float t = CraftArrival(sub, main);
                if (t >= eta) { continue; }
                eta = t;
                best = sub;
            }
            return best;
        }

        /// <summary>
        /// 2.21.3 review fix 2: a hostile craft the crew knows of that is still around, closing or not (the change back waits
        /// for it): docked or latched to us (<paramref name="docked"/>), or its hull within <paramref name="within"/> px of ours.
        /// <paramref name="skip"/>: crafts left out (see <see cref="HostileCraft"/>).
        /// </summary>
        internal static Submarine HostileCraftNear(float within, out bool docked, Func<Submarine, bool> skip = null)
        {
            docked = false;
            var main = Submarine.MainSub;
            if (main == null) { return null; }
            double now = Timing.TotalTime;
            Submarine near = null;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || sub == main || sub.Removed || WorldState.IsCrewSub(sub) || HomeScope.IsHome(sub) || !CarriesKnownHostile(sub, main, now)) { continue; }
                if (skip != null && skip(sub)) { continue; }
                if (sub.IsConnectedTo(main))
                {
                    docked = true;
                    return sub;
                }
                if (near == null && Gap(sub, main) <= within) { near = sub; }
            }
            return near;
        }

        /// <summary>
        /// 2.21.3 scenario gaps (row 23, T2's premise, read-only for the monitors): a craft within <paramref name="within"/> px
        /// of our hull (or docked) carrying alive hostile humans of which the crew knows none, so T2 can't see it; null: none.
        /// <paramref name="aboard"/>: how many hostile humans are on it.
        /// </summary>
        internal static Submarine UnknownHostileCraft(float within, out int aboard)
        {
            aboard = 0;
            var main = Submarine.MainSub;
            if (main == null) { return null; }
            double now = Timing.TotalTime;
            foreach (var sub in Submarine.Loaded)
            {
                if (sub == null || sub == main || sub.Removed || WorldState.IsCrewSub(sub) || HomeScope.IsHome(sub)) { continue; }
                if (!sub.IsConnectedTo(main) && Gap(sub, main) > within) { continue; }
                int n = Character.CharacterList.Count(c => c != null && !c.Removed && !c.IsDead && c.IsHuman && c.Submarine == sub && HomeScope.HostileHere(c));
                if (n == 0 || CarriesKnownHostile(sub, main, now)) { continue; }
                aboard = n;
                return sub;
            }
            return null;
        }

        /// <summary>2.22.2 (§19.3): the gap between a craft's bounding box and our sub's (px; 0 when they overlap), for the incident's range.</summary>
        internal static float CraftGap(Submarine craft, Submarine main) => Gap(craft, main);

        /// <summary>The gap between two subs' bounding boxes (px; 0 when they overlap).</summary>
        private static float Gap(Submarine craft, Submarine main)
        {
            var a = craft.Borders;
            var b = main.Borders;
            float al = craft.WorldPosition.X + a.X, at = craft.WorldPosition.Y + a.Y;
            float bl = main.WorldPosition.X + b.X, bt = main.WorldPosition.Y + b.Y;
            return ContactClock.BoxGap(al, al + a.Width, at - a.Height, at, bl, bl + b.Width, bt - b.Height, bt);
        }

        /// <summary>A hostile human aboard the craft that the crew knows about (a tracked contact; awareness off: within sonar range).</summary>
        private static bool CarriesKnownHostile(Submarine sub, Submarine main, double now) => KnownHostilesAboard(sub, main, now).Any();

        /// <summary>
        /// The hostile humans aboard <paramref name="sub"/> the crew knows about (feature C rates armour by them: only what is
        /// known, IC2): a tracked contact, or with awareness off within sonar range of <paramref name="main"/>.
        /// </summary>
        internal static IEnumerable<Character> KnownHostilesAboard(Submarine sub, Submarine main, double now)
        {
            if (sub == null || main == null) { yield break; }
            foreach (var c in Character.CharacterList)
            {
                if (c == null || c.Removed || c.IsDead || !c.IsHuman || c.Submarine != sub || !HomeScope.HostileHere(c)) { continue; }
                if (Awareness.Enabled ? Tracked(c, now) : Vector2.Distance(c.WorldPosition, main.WorldPosition) <= Sonar.DefaultSonarRange) { yield return c; }
            }
        }

        /// <summary>Seconds until <paramref name="craft"/> reaches <paramref name="main"/>'s hull: box gap over the closing speed of the two subs.</summary>
        internal static float CraftArrival(Submarine craft, Submarine main)
        {
            float gap = Gap(craft, main);
            Vector2 offset = craft.WorldPosition - main.WorldPosition;
            Vector2 relative = ConvertUnits.ToDisplayUnits(craft.Velocity) - ConvertUnits.ToDisplayUnits(main.Velocity);
            if (!MathUtils.IsValid(relative)) { relative = Vector2.Zero; }
            float dist = offset.Length();
            float closing = dist > 1f ? -Vector2.Dot(relative, offset / dist) : 0f;
            return ContactClock.CraftEta(gap, closing, MinClosing, RealClosing, NearCraft);
        }

        /// <summary>The battle alarm is on (a fight, a boss, or a fresh lead the watch turns to).</summary>
        internal static bool AlarmOn => Alarm;

        /// <summary>
        /// The battle alarm is on with a creature (not a human) as the fresh lead threat; <paramref name="arrival"/>: seconds
        /// until it reaches the hull (the watch's own estimate).
        /// </summary>
        internal static bool MonsterLead(out float arrival)
        {
            arrival = float.PositiveInfinity;
            if (!Alarm || !FreshLead || lead == null || lead.IsHuman) { return false; }
            arrival = Math.Max(0f, leadArrival);
            return true;
        }
    }
}
