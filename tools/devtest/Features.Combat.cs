// What the test harness reads and sets in Combat's classes, each member a part of its class (2.27.0 R4: it stood among the feature's own
// code). A member the harness no longer calls is deleted.
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static partial class FieldsOfFire
    {
        /// <summary>A work spot within a manned (or with <paramref name="includeMannable"/> a mannable) turret's field of fire, whatever comes.</summary>
        internal static bool CoversPoint(Vector2 point, out string byGun, bool includeMannable = false)
        {
            byGun = null;
            if (!Settings.Enabled) { return false; }
            Refresh(GameClock.Now);
            var cover = Best(point, null, out _, out byGun);
            return cover == Cover.Manned || (includeMannable && cover == Cover.Mannable);
        }

        /// <summary>A usable turret that could aim at the point, manned or not (the test harness picks a spot with it).</summary>
        internal static Gunnery.Gun AimableAt(Vector2 point, float strength)
        {
            Refresh(GameClock.Now);
            return fields.FirstOrDefault(f => !f.Gun.Item.Removed && f.Unusable == null && Suits(f.Profile, strength, Settings.Large) &&
                CanAim(f.Profile, f.Gun.Item.WorldPosition, f.Min, f.Max, f.Gun.Turret.AIRange, point, Settings.Reach, out _))?.Gun;
        }
    }

    internal static partial class Gunnery
    {
        /// <summary>
        /// For the smoke check: the plan's view of these bots for these turrets as the live plan builds it (skill, the turret
        /// each one's task points at now, walking seconds, what drafting it costs; not held).
        /// </summary>
        internal static List<PlanHand> HandsFor(IReadOnlyList<Character> bots, List<Gun> cand, double now) => HandsFor(bots, cand, now, GunOn, minds: true);

        /// <summary>For the smoke check: walking seconds from the bot to the turret as the plan counts them.</summary>
        internal static float WalkSeconds(Character bot, Gun g) => Walk(bot, g);

        /// <summary>For the smoke check: a second gunner kept from its turret longer than this has been held on to too long (the release delay plus two updates).</summary>
        internal static double MateAwayLimit => HandoverDelay + 2 * UpdateInterval;
    }
}
