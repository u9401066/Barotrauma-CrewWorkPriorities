using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Following from the water into a site: one owner of the steering, and the site's door on the way in. 2.20.5: the
    /// player went into a wreck's airlock and shut its outer door; the escort outside got 12 s turns of CWP's route with 4 s
    /// back to a vanilla go-to that had no path (standing still, "沒法到那兒！" 8 times), nobody opened the door, and after
    /// 2 min 40 s the player came back out for it.
    /// </summary>
    internal static partial class Travel
    {
        /// <summary>How often vanilla's pathfinder is asked whether it has a way now (without handing it the steering).</summary>
        private const double ProbeInterval = 3.0;
        /// <summary>The other answer has to hold this long before the steering changes hands.</summary>
        private const double OwnerHold = 2.0;
        /// <summary>The way they went in this close: its door is worked from here.</summary>
        private const float DoorReach = 600f;

        private static readonly Dictionary<Character, double> ownerSaid = new Dictionary<Character, double>();

        /// <summary>
        /// The lead is in a site, the bot in the water: CWP steers while vanilla's pathfinder has no (good) way to them.
        /// Asked again every <see cref="ProbeInterval"/> s; the steering only changes hands once the other answer held
        /// <see cref="OwnerHold"/> s. Fresh (it just came to this), the first answer decides at once.
        /// </summary>
        private static bool OwnsOutside(Character bot, Character lead, Chase s, double now)
        {
            bool fresh = now - s.OwnerSeen > 2.0;
            s.OwnerSeen = now;
            if (fresh || now >= s.NextProbe)
            {
                s.NextProbe = now + ProbeInterval;
                s.VanillaWay = VanillaWay(bot, lead);
            }
            bool want = !s.VanillaWay;
            if (!fresh && want != s.Ours)
            {
                if (double.IsNaN(s.SwitchSince)) { s.SwitchSince = now; }
                // R20 hold: the owner switch must hold OwnerHold
                if (now - s.SwitchSince < OwnerHold) { return s.Ours; }
            }
            s.SwitchSince = double.NaN;
            if (want == s.Ours && !fresh) { return s.Ours; }
            s.Ours = want;
            if (!ownerSaid.TryGetValue(bot, out double said) || now - said > 30.0)
            {
                if (ownerSaid.Count > 64) { ownerSaid.Clear(); }
                ownerSaid[bot] = now;
                Escort.Log(bot, want ? $"原版沒有去 {lead.Name} 那裡的路（門關著或路點沒接上）→ 由我照他的路線跟進去，每 {ProbeInterval:0} 秒再看原版有沒有路"
                    : $"原版找到去 {lead.Name} 那裡的路了 → 交給原版", Color.LightBlue);
            }
            return s.Ours;
        }

        /// <summary>Vanilla's pathfinder has a way from here to the lead that isn't far round (asked directly: nothing steers).</summary>
        private static bool VanillaWay(Character bot, Character lead)
        {
            if (bot.AIController is not HumanAIController ai || ai.PathSteering?.PathFinder == null) { return false; }
            var path = Compat.FindPath(ai.PathSteering.PathFinder, bot.SimPosition, bot.GetRelativeSimPosition(lead), bot.Submarine, "CWP follow probe");
            if (path == null || path.Unreachable || path.Nodes.Count == 0) { return false; }
            float limit = Vector2.Distance(bot.WorldPosition, lead.WorldPosition) * DetourFactor + DetourExtra;
            float length = 0f;
            Vector2 at = bot.WorldPosition;
            foreach (var node in path.Nodes)
            {
                length += Vector2.Distance(at, node.WorldPosition);
                at = node.WorldPosition;
                if (length > limit) { return false; }
            }
            return true;
        }

        /// <summary>
        /// Near where the lead went in (their route's first point inside the site, else the lead): a closed door of the
        /// site on the line there is opened from out here (<see cref="OpenAhead"/>). False: no such door to work on.
        /// </summary>
        private static bool DoorIntoSite(Character bot, Character lead, Submarine site, Chase s, float deltaTime, double now)
        {
            if (bot.CurrentHull != null) { return false; }
            Vector2 beyond = Trail.EntryOf(lead, site, out Vector2 inside, out _) ? inside : lead.WorldPosition;
            if (Vector2.DistanceSquared(bot.WorldPosition, beyond) > DoorReach * DoorReach) { return false; }
            return OpenAhead(bot, s, beyond, deltaTime, now, site);
        }

        /// <summary>The route gives nothing this moment: a short way round the edge to where they went in (<see cref="LocalPath"/>). False: none.</summary>
        private static bool TowardsEntry(Character bot, Character lead, Submarine site)
        {
            // A way round is searched at most once a second (it is a search, and none found stays none for a moment).
            var s = Of(bot);
            double now = Timing.TotalTime;
            // R20 instance: one traveller's entry plan
            if (now < s.NextEntryPlan) { return false; }
            s.NextEntryPlan = now + 1.0;
            if (!Trail.EntryOf(lead, site, out Vector2 inside, out Vector2 before)) { return false; }
            Vector2 to = Vector2.DistanceSquared(bot.WorldPosition, before) > ArriveRange * ArriveRange ? before : inside;
            return LocalPath.Plan(bot, to) != null;
        }

        /// <summary>Following into a site from the water: CWP has the steering now (the smoke check reads it).</summary>
        internal static bool OwnsEntry(Character bot) =>
            bot != null && chases.TryGetValue(bot, out var s) && s.Ours && Timing.TotalTime - s.OwnerSeen < 2.0;

        /// <summary>When vanilla's pathfinder was last asked for this bot and what it said (the smoke check reads it).</summary>
        internal static bool VanillaHasWay(Character bot) => bot != null && chases.TryGetValue(bot, out var s) && s.VanillaWay;
    }
}
