using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 2.21.0 (phase 3): the fire team as leases. The 2.20.7 team decides who fights the fire; with &lt;Board claims&gt; on,
    /// each member also holds a FireTeam lease (one slot per member of its room's team), so the board sees it: Admit parks
    /// the member's less important lease (a gun post, the watch) and refuses work that would take it away, and a member
    /// that stops fighting (no fire-fighting objective, no longer a candidate) loses the lease after the class's park and
    /// expiry and leaves the team, another taking its place. A refusal keeps the 2.20.7 member (journalled). Off: 2.20.7.
    /// </summary>
    internal static partial class FireFighting
    {
        /// <summary>A fire aboard is ship damage with a running clock: the claim's offer carries one, so no mind declines it (the 2.20.7 team decides).</summary>
        private const float ClaimClock = 60f;
        /// <summary>A member whose lease the board ended isn't put back on the team for this long (another takes the slot).</summary>
        private const double LostFor = 15.0;

        /// <summary>The roster's part of who may join (FireFighting.Eligible): able, aboard or at home, both hands, no order, not on more important leased work.</summary>
        private static readonly FreeNeed TeamNeed = new FreeNeed(WorkKind.FireTeam, WorkClass.Ship, float.NaN, null,
            FreeFlags.MainSub | FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.Leased);

        /// <summary>The members' leases.</summary>
        private static readonly ClaimBook book = new ClaimBook(WorkKind.FireTeam, Dropped);
        /// <summary>The last offer per member (republished between flames, while the team is held).</summary>
        private static readonly Dictionary<Character, WorkOffer> offers = new Dictionary<Character, WorkOffer>();
        /// <summary>Members the board took off the team, and when.</summary>
        private static readonly Dictionary<Character, double> lost = new Dictionary<Character, double>();

        /// <summary>The fire team's leases (the smoke check compares them with the team).</summary>
        internal static ClaimBook TeamClaims => book;

        /// <summary>Forgets the leases (round start: the board forgets its own).</summary>
        private static void ResetLeases()
        {
            book.Clear();
            offers.Clear();
            lost.Clear();
        }

        /// <summary>The board took this bot off the team a moment ago (claims on): it isn't added back yet.</summary>
        private static bool LostLease(Character c) =>
            lost.Count > 0 && lost.TryGetValue(c, out double at) && Timing.TotalTime - at < LostFor && WorkBoard.IsOn(WorkKind.FireTeam);

        /// <summary>After the team's refresh: every member holds its lease (claims on), the others' are released; off: nothing (2.20.7).</summary>
        private static void SyncLeases()
        {
            if (!Config.IsAuthority) { return; }
            if (!WorkBoard.IsOn(WorkKind.FireTeam))
            {
                if (book.Count > 0) { book.ReleaseAll(LeaseEnd.Reset, "滅火隊不再登記租約"); }
                offers.Clear();
                return;
            }
            WorkBoard.Guard(WorkKind.FireTeam, HoldTeam, book.Clear);
        }

        /// <summary>Asks for (or beats) each member's lease; releases the leases of bots no longer on the team.</summary>
        private static void HoldTeam()
        {
            if (assigned.Count == 0)
            {
                if (book.Count > 0) { book.ReleaseAll(LeaseEnd.Done, burning.Count == 0 ? "火已撲滅" : "不在滅火隊了"); }
                offers.Clear();
                return;
            }
            book.ReleaseUnless(assigned.Contains, LeaseEnd.Released, "不在滅火隊了");
            foreach (var bot in assigned.ToList())
            {
                if (!assigned.Contains(bot) || !Config.IsManagedBot(bot)) { continue; }
                var hull = TeamHull(bot);
                WorkOffer offer;
                if (hull != null) { offer = OfferFor(bot, hull); }
                else if (!offers.TryGetValue(bot, out offer)) { continue; }
                offers[bot] = offer;
                var need = new FreeNeed(WorkKind.FireTeam, WorkClass.Ship, float.NaN, hull, TeamNeed.Flags, TeamNeed.Claims);
                book.Hold(bot, offer, need, "滅火隊（照 2.20.7 的挑選）", ExtinguishLoop(bot), () => Present(bot));
            }
            foreach (var bot in offers.Keys.Where(b => !assigned.Contains(b)).ToList()) { offers.Remove(bot); }
        }

        /// <summary>The room a member's lease is about: the one it already has while it burns, else the nearest burning room it knows of.</summary>
        private static Hull TeamHull(Character bot)
        {
            if (burning.Count == 0) { return null; }
            if (book.Of(bot) is BoardLease mine)
            {
                foreach (var h in burning) { if (h.ID == mine.Key.Target) { return h; } }
            }
            Hull best = null;
            float bestDistance = float.MaxValue;
            foreach (var h in burning)
            {
                if (!Awareness.Knows(bot, Awareness.Kind.Fire, h)) { continue; }
                float d = Math.Abs(h.WorldPosition.X - bot.WorldPosition.X) + Math.Abs(h.WorldPosition.Y - bot.WorldPosition.Y) * 3f;
                if (d < bestDistance) { best = h; bestDistance = d; }
            }
            return best ?? burning[0];
        }

        /// <summary>The member's task: its room's fire, one slot per member ("滅火隊@引擎室").</summary>
        private static WorkOffer OfferFor(Character bot, Hull hull)
        {
            var key = new WorkKey(WorkKind.FireTeam, hull.ID, book.Slot(bot, hull.ID));
            string room = (HomeScope.PlaceOf(hull.Submarine) == HomePlace.Station ? "哨站" : "") + (hull.DisplayName?.Value ?? hull.ToString());
            return new WorkOffer(key, $"滅火隊@{room}", "FireFighting", LeaseRules.ClassValue(WorkClass.Ship), clock: ClaimClock, siteHull: hull.ID,
                needs: WorkNeeds.BothHands, ttl: 3f);
        }

        /// <summary>The member is at it: on the team and, while a fire burns, still a candidate with its fire-fighting objective in its list.</summary>
        private static bool Present(Character bot) =>
            assigned.Contains(bot) && (burning.Count == 0 || (IsCandidate(bot, out _) && ExtinguishLoop(bot) != null));

        /// <summary>The bot's vanilla fire-fighting objective (the profile's), null: none.</summary>
        private static AIObjective ExtinguishLoop(Character bot)
        {
            var fires = (bot?.AIController as HumanAIController)?.ObjectiveManager?.GetObjective<AIObjectiveExtinguishFires>();
            return fires == null || fires.Abandon || fires.IsCompleted ? null : fires;
        }

        /// <summary>The board ended a member's lease (no presence, unfit…): it leaves the team, and another is picked at the next refresh.</summary>
        private static void Dropped(Character bot, LeaseEnd end, string why)
        {
            if (!assigned.Remove(bot)) { return; }
            lost[bot] = Timing.TotalTime;
            offers.Remove(bot);
            teamComplete = false;
            if (Config.IsAuthority) { Journal.Note(Journal.Handover, $"滅火隊：{bot.Name} 離隊（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}）→ 另找人補上"); }
        }
    }
}
