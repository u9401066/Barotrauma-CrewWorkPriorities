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
        /// <summary>
        /// A fire aboard is ship damage with a running clock: the claim's offer carries one, so no mind declines it (the 2.20.7
        /// team decides). 2.21.1: only with &lt;DamageFixes fireclock="false"&gt;; otherwise the proxy clock (<see cref="ClockFor"/>).
        /// </summary>
        private const float ClaimClock = 60f;
        /// <summary>A member whose lease the board ended isn't put back on the team for this long (another takes the slot).</summary>
        private const double LostFor = 15.0;

        /// <summary>The roster's part of who may join (FireFighting.Eligible): able, aboard or at home, both hands, no order, not on more important leased work.</summary>
        private static readonly FreeNeed TeamNeed = new FreeNeed(WorkKind.FireTeam, WorkClass.Ship, float.NaN, null,
            FreeFlags.MainSub | FreeFlags.Aboard | FreeFlags.BothHands, FreeClaims.Leased);

        /// <summary>The members' leases (the 2.20.7 team; 2.22.8: never held while the board grants the team).</summary>
        // R36 kept fireboard 2.22.10
        private static readonly ClaimBook book = new ClaimBook(WorkKind.FireTeam, Dropped) { DropsRefused = () => CountsLeases }; // R35 legacy fireboard
        /// <summary>The last offer per member (republished between flames, while the team is held).</summary>
        private static readonly Dictionary<Character, WorkOffer> offers = new Dictionary<Character, WorkOffer>();
        /// <summary>Members the board took off the team, and when.</summary>
        private static readonly Dictionary<Character, double> lost = new Dictionary<Character, double>();
        /// <summary>
        /// Members whose claim was refused for a damage-control duty they still held, and when first: the dispatch drops that
        /// duty in the same second (a fire-team member isn't one of its hands), so the claim is asked again before they count as refused.
        /// </summary>
        private static readonly Dictionary<Character, double> yielding = new Dictionary<Character, double>();
        /// <summary>Seconds a member refused for its duty stays on the team (counted) while the dispatch lets the duty go.</summary>
        private const double YieldGrace = 2.5;

        /// <summary>The fire team's leases (the smoke check compares them with the team).</summary>
        internal static ClaimBook TeamClaims => book; // R36 kept fireboard 2.22.10

        /// <summary>Forgets the leases (round start: the board forgets its own).</summary>
        private static void ResetLeases()
        {
            book.Clear();
            offers.Clear();
            lost.Clear();
            yielding.Clear();
        }

        /// <summary>The board took this bot off the team a moment ago (claims on): it isn't added back yet.</summary>
        private static bool LostLease(Character c) =>
            lost.Count > 0 && lost.TryGetValue(c, out double at) && Timing.TotalTime - at < LostFor && WorkBoard.IsOn(WorkKind.FireTeam);

        /// <summary>After the team's refresh: every member holds its lease (claims on), the others' are released; off: nothing (2.20.7).</summary>
        private static void SyncLeases()
        {
            if (!Config.IsAuthority) { return; }
            // 2.22.8 (K1): the board grants the team (fireboard): the 2.20.7 book holds nothing (a hold found is counted for 火場 (a)).
            if (BoardDecides)
            {
                if (book.Count > 0)
                {
                    claimsWhileBoard += book.Count;
                    book.ReleaseAll(LeaseEnd.Reset, "滅火隊改由工作板授予");
                }
                offers.Clear();
                yielding.Clear();
                return;
            }
            if (!WorkBoard.IsOn(WorkKind.FireTeam))
            {
                if (book.Count > 0) { book.ReleaseAll(LeaseEnd.Reset, "滅火隊不再登記租約"); }
                offers.Clear();
                return;
            }
            // 2.22.9 (D1): a failing pass forgets its claims (as the 2.20.7 delegate did) and counts a strike.
            WorkBoard.Guard(WorkKind.FireTeam, () =>
            {
                try { HoldTeam(); }
                catch
                {
                    book.Clear();
                    throw;
                }
            });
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
                // R35 legacy fireboard
                var verdict = book.Hold(bot, offer, need, "滅火隊（fireboard 關：舊的挑選）", ExtinguishLoop(bot), () => Present(bot));
                if (verdict != AdmitVerdict.Refuse) { yielding.Remove(bot); }
                else if (CountsLeases && !yielding.ContainsKey(bot) && Leases.CurrentOf(bot) is BoardLease duty && duty.Kind == WorkKind.DamageDuty)
                {
                    RefusedForDuty(bot, offer, duty);
                }
            }
            foreach (var gone in yielding.Keys.Where(b => !assigned.Contains(b)).ToList()) { yielding.Remove(gone); }
            foreach (var bot in offers.Keys.Where(b => !assigned.Contains(b)).ToList()) { offers.Remove(bot); }
        }

        /// <summary>
        /// A member refused for the damage-control duty it holds. The fire worth at least the duty without its stick (the
        /// refusal was the stick or the tenure: a repair without a clock, a far fire on a short clock): it waits on the team,
        /// counted, while the dispatch gives the duty up (a fire-team member isn't one of its hands), and asks again. The duty
        /// worth more on its own (a breach on a shorter real clock): the board's refusal stands, and it leaves the team now,
        /// before the dispatch, later this same second, would drop the duty for a member; another is recruited.
        /// </summary>
        private static void RefusedForDuty(Character bot, in WorkOffer fire, BoardLease duty)
        {
            string why = book.RefusedWhy(bot) ?? "被拒";
            string clocks = $"火 {ClockWords(fire.Clock)}，{duty.Label} {ClockWords(duty.Offer.Clock)}";
            if (LeaseRules.WorthOf(fire, ClearingHouse.Horizon) >= duty.Worth)
            {
                yielding[bot] = Timing.TotalTime;
                Audit.Count(Audit.Mechanism.FireTeam, "被拒等損管放手");
                Journal.Verbose(Journal.Handover, $"滅火隊：{bot.Name} 還拿著損管任務（{why}；{clocks}）→ 火不比它輕，損管會讓出來，先留在隊上，下一秒再拿");
                return;
            }
            assigned.Remove(bot);
            lost[bot] = Timing.TotalTime;
            offers.Remove(bot);
            teamComplete = false;
            Audit.Count(Audit.Mechanism.FireTeam, "被拒換人（損管更急）");
            Journal.Note(Journal.Handover, $"滅火隊：{bot.Name} 留在 {duty.Label}（{why}；{clocks}）→ 損管比較急，不入隊，另找人補上");
        }

        /// <summary>A clock in words ("40 秒"; "沒有時鐘").</summary>
        private static string ClockWords(float clock) => float.IsNaN(clock) || float.IsInfinity(clock) ? "沒有時鐘" : $"{clock:0} 秒";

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
            return new WorkOffer(key, $"滅火隊@{room}", "FireFighting", LeaseRules.ClassValue(WorkClass.Ship), clock: ClockFor(hull), siteHull: hull.ID,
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

        /// <summary>
        /// The board ended a member's lease (no presence, unfit…): it leaves the team, and another is picked at the next
        /// refresh. 2.21.1 (4c): it is kept off the team for <see cref="LostFor"/> only when the lease's cause blames it
        /// (<see cref="EndCauses.Penalised"/>: Unknown, as in 2.21.0, or it didn't come, got stuck, gave up); a reflex, an
        /// order or more urgent work doesn't.
        /// </summary>
        private static void Dropped(Character bot, LeaseEnd end, string why)
        {
            if (!assigned.Remove(bot)) { return; }
            var cause = book.LastCause(bot);
            bool penalised = EndCauses.Penalised(cause);
            if (penalised) { lost[bot] = Timing.TotalTime; }
            else { Audit.Count(Audit.Mechanism.FireTeam, "離隊不記退避"); }
            offers.Remove(bot);
            teamComplete = false;
            if (!Config.IsAuthority) { return; }
            string words = cause == EndCause.Unknown ? "" : $"，{EndCauses.Words(cause)}";
            Journal.Note(Journal.Handover, $"滅火隊：{bot.Name} 離隊（{(string.IsNullOrEmpty(why) ? end.ToString() : why)}{words}）→ 另找人補上{(penalised ? "" : "（不算他的錯，可以馬上回隊）")}");
        }

        /// <summary>
        /// 2.21.1 (S1): the known burning rooms at home nobody on the team covers (the dispatch publishes them as open offers):
        /// not being contained (shut in on purpose), and no member's lease on the room (board deciding the fire team), or no
        /// member at all (board not deciding it).
        /// </summary>
        internal static IEnumerable<Hull> UncoveredFires()
        {
            foreach (var hull in burning)
            {
                if (!FireSafety.Containing(hull) && !Covered(hull)) { yield return hull; }
            }
        }

        /// <summary>Someone on the team is on this room's fire (its lease's target; 2.22.8: the board's lease while it grants the team), or, without the board deciding the team, the team has anyone.</summary>
        private static bool Covered(Hull hull)
        {
            if (BoardDecides) { return BoardLeaseOn(hull) != null; }
            if (!WorkBoard.IsOn(WorkKind.FireTeam)) { return assigned.Count > 0; }
            foreach (var bot in book.Holders)
            {
                if (book.Of(bot)?.Key.Target == hull.ID) { return true; }
            }
            return false;
        }

        /// <summary>The team counts only members holding a lease (4b): the board deciding the fire team (2.22.9: &lt;DamageFixes teamleased&gt; retired).</summary>
        private static bool CountsLeases => WorkBoard.IsOn(WorkKind.FireTeam);

        /// <summary>
        /// 2.21.1 (4b): the members that count toward the team. With <see cref="CountsLeases"/>, a member whose claim was
        /// refused (it stays on work worth more) leaves the team, isn't picked again for <see cref="LostFor"/>, and another
        /// is recruited; only members holding their lease count. One refused for a damage-control duty the fire outweighs
        /// stays on the team for <see cref="YieldGrace"/> (the dispatch lets the duty go for a fire-team member) and counts
        /// meanwhile (no one is recruited in its place), and is asked again; refused once more, it leaves. Off: every member,
        /// as in 2.21.0 (a refused one counted).
        /// </summary>
        private static int CountedMembers()
        {
            if (!CountsLeases) { return assigned.Count; }
            double now = Timing.TotalTime;
            foreach (var bot in assigned.ToList())
            {
                string why = book.RefusedWhy(bot);
                if (why == null) { continue; }
                if (yielding.TryGetValue(bot, out double since) && now - since < YieldGrace) { continue; }
                yielding.Remove(bot);
                assigned.Remove(bot);
                lost[bot] = now;
                offers.Remove(bot);
                Audit.Count(Audit.Mechanism.FireTeam, "被拒換人");
                Journal.Note(Journal.Handover, $"滅火隊：{bot.Name} 沒拿到租約（{why}）→ 不算人手，另找人補上");
            }
            return assigned.Count(b => book.Of(b) != null || (yielding.TryGetValue(b, out double at) && now - at < YieldGrace));
        }
    }
}
