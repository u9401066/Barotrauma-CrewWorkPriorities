using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// Step 6 of the tick: the bids of the free bots for the live offers of board-solved kinds (neutral worth minus the walk,
    /// the mind's personal term, its verdict), the clearing house's plan, and the grants (leases now, callbacks and lines
    /// queued); shadow kinds only log what they would grant. On a small crew the other offers get neutral advisory bids
    /// for the sequencer.
    /// </summary>
    internal static partial class WorkBoard
    {
        /// <summary>A decline is voiced once per bot and task in this many seconds.</summary>
        public const double DeclineVoiceGap = 120.0;

        /// <summary>The live offers of board-solved kinds that are on or in shadow (this tick).</summary>
        private static readonly List<WorkOffer> boardOffers = new List<WorkOffer>();
        /// <summary>Every live unblocked offer (the sequencer's input).</summary>
        private static readonly List<WorkOffer> allOffers = new List<WorkOffer>();
        /// <summary>The bids handed to the clearing house (board-solved only).</summary>
        private static readonly List<BidRow> boardBids = new List<BidRow>();
        /// <summary>The live leases as rows (this tick).</summary>
        private static readonly List<LeaseRow> leaseRows = new List<LeaseRow>();
        /// <summary>The bots that pass an offer's free test (reused).</summary>
        private static readonly List<Character> candidates = new List<Character>();
        /// <summary>The finite bidders of one offer with their neutral bid and personal term (reused).</summary>
        private static readonly List<(Character Bot, float Neutral, float Personal)> rowsNow = new List<(Character, float, float)>();
        /// <summary>Each bidder's verdict on each task (this tick), voiced when it wins.</summary>
        private static readonly Dictionary<(int, WorkKey), MindVerdict> verdicts = new Dictionary<(int, WorkKey), MindVerdict>();
        /// <summary>
        /// The bidders of an unheld task the board decides that were asked only dry (a bidder above them took it), with the
        /// alternatives they were asked with (this tick): one the plan picks anyway is asked for real at its grant.
        /// </summary>
        private static readonly Dictionary<(int, WorkKey), int> askedDry = new Dictionary<(int, WorkKey), int>();
        /// <summary>Each bidder's seconds to each task (this tick), for the lines.</summary>
        private static readonly Dictionary<(int, WorkKey), float> secondsTo = new Dictionary<(int, WorkKey), float>();
        /// <summary>When each bot last voiced its decline of each task.</summary>
        private static readonly Dictionary<(int, WorkKey), double> declineSaid = new Dictionary<(int, WorkKey), double>();
        /// <summary>Who the shadow line last named for each key.</summary>
        private static readonly Dictionary<WorkKey, int> shadowSaid = new Dictionary<WorkKey, int>();
        /// <summary>Since when every feasible bidder has declined each key (the clearing house's floor clock, kept between solves).</summary>
        private static readonly Dictionary<WorkKey, double> declinedSince = new Dictionary<WorkKey, double>();

        /// <summary>Step 6: bids, the plan, the grants.</summary>
        private static void Clear(double now)
        {
            lastBids.Clear();
            boardBids.Clear();
            boardOffers.Clear();
            allOffers.Clear();
            verdicts.Clear();
            askedDry.Clear();
            secondsTo.Clear();
            LastGrants.Clear();
            grantLayers.Clear();
            BeginCells();
            var bots = Roster.Bots;
            bool small = bots.Count > 0 && bots.Count <= Settings.SmallCrew;
            foreach (var entry in WorkFeed.Live())
            {
                // 2.21.1 (S1): an open, read-only offer is only seen (the backlog counts it), never bid on, granted or sequenced.
                if (entry.State == FeedState.Blocked || entry.Offer.Advisory) { continue; }
                var offer = entry.Offer;
                var kind = offer.Key.Kind;
                var spec = Executor.Spec(kind);
                allOffers.Add(offer);
                bool board = spec.Solver == KindSolver.Board && (IsOn(kind) || IsShadow(kind));
                if (board) { boardOffers.Add(offer); }
                if (board || small) { Bid(offer, spec, bots, consider: board); }
            }
            if (boardOffers.Count == 0)
            {
                NoteTimers(now);
                Solved(null, now);
                return;
            }
            leaseRows.Clear();
            foreach (var l in Leases.Table) { leaseRows.Add(l.ToRow()); }
            // 2.22.2 (§5, §22 fix 2): the layered solve (Life, Ship, Rest) with the holders' grace (2.22.9: always; layers,
            // lives and helmhold retired), then 2.22.9's grant budget post-pass (WorkBoard.Budget.cs).
            BeforeSolve();
            var plan = ClearingHouse.SolveLayered(boardOffers, layers, Roster.Rows, boardBids, leaseRows, now, declinedSince, Weights.Default, Graced(now), true);
            foreach (var note in plan.Notes) { Journal.Verbose(Journal.Board, note); }
            BudgetPass(plan);
            for (int i = 0; i < plan.Grants.Count; i++)
            {
                if (BudgetDropped(i)) { continue; }
                var g = plan.Grants[i];
                LastGrants[g.Key] = g;
                if (i < plan.Layers.Count) { grantLayers[g.Key] = plan.Layers[i]; }
                try { Grant(g, bots); }
                catch (Exception e) { Strike(g.Key.Kind, e); }
            }
            NoteTimers(now);
            Solved(plan, now);
        }

        /// <summary>The layer each grant of the last solve was made in (layered solve only).</summary>
        private static readonly Dictionary<WorkKey, Layer> grantLayers = new Dictionary<WorkKey, Layer>();
        /// <summary>The layer of each grant of the last solve (the live check's layer order).</summary>
        internal static IReadOnlyDictionary<WorkKey, Layer> LastGrantLayers => grantLayers;
        /// <summary>Since when each held key's holder has had no open cell of its own (§22 fix 2).</summary>
        private static readonly Dictionary<WorkKey, double> holderBlockedSince = new Dictionary<WorkKey, double>();
        /// <summary>The keys in their holder's grace this solve (reused).</summary>
        private static readonly HashSet<WorkKey> graceKeys = new HashSet<WorkKey>();

        /// <summary>
        /// §22 fix 2: the held board offers whose holder has no feasible bid of its own (a briefly higher objective, a busy
        /// cell) for less than Weights.HolderGrace seconds: nobody else is granted them meanwhile.
        /// </summary>
        private static HashSet<WorkKey> Graced(double now)
        {
            graceKeys.Clear();
            float grace = Weights.Default.HolderGrace;
            foreach (var offer in boardOffers)
            {
                var key = offer.Key;
                var holder = Leases.Holder(key)?.Bot;
                if (holder == null) { holderBlockedSince.Remove(key); continue; }
                bool open = false;
                foreach (var b in boardBids)
                {
                    if (b.MemberId == holder.ID && b.Key.Equals(key) && !float.IsNaN(b.Total) && !float.IsInfinity(b.Total)) { open = true; break; }
                }
                if (open) { holderBlockedSince.Remove(key); continue; }
                if (!holderBlockedSince.TryGetValue(key, out double since)) { holderBlockedSince[key] = since = now; }
                if (now - since < grace) { graceKeys.Add(key); }
            }
            return graceKeys;
        }

        /// <summary>
        /// The bids of the bots that pass the offer's free test; <paramref name="consider"/>: with the mind's term and verdict
        /// (board-solved). Life work nobody bids on while a tether is out is bid on again with the life floor (a tethered bot
        /// refused only by its tether bids: the free test's "someone else could" counts bots the cost then rules out, such as
        /// the rescuer and the patient; Award's Admit drops the tether of a winner). Never for a cover request.
        /// </summary>
        private static void Bid(in WorkOffer offer, KindSpec spec, IReadOnlyList<Character> bots, bool consider)
        {
            FreeNeed need;
            try { need = spec.NeedOf?.Invoke(offer) ?? FreeNeed.For(offer); }
            catch (Exception e) { Strike(offer.Key.Kind, e); return; }
            int made = BidWith(offer, spec, bots, consider, need, scope: true);
            // 2.22.10 review (invariants-3): the docked scope never leaves work unbid. When every bot aboard it kept failed later
            // (appraisal, cost: unreachable, no tool, too far), the station bots bid as well (the scope is undone for this offer).
            // 2.22.10 audit (perf-3): only the station bots the scope left out are asked again; the bots aboard made no bid.
            if (made == 0 && scopedNow > 0)
            {
                DockScoped -= scopedNow;
                made = BidWith(offer, spec, bots, consider, need, scope: false, stationOnly: true);
            }
            // A cover request (Life with coverclass) saves no life by itself: the one asking goes anyway, so no life floor.
            if (consider && made == 0 && offer.Class == WorkClass.Life && offer.Key.Kind != WorkKind.Cover && Leases.TetherCount > 0) { BidWith(offer, spec, bots, consider, need.With(FreeFlags.LifeFloor)); }
        }

        /// <summary>2.22.10 (selfcheck-10): bids this round left out by <see cref="DockScope"/> (a station bot, per offer and tick).</summary>
        internal static int DockScoped { get; private set; }
        /// <summary>The station bots the last bidding pass left out (0: the scope did not act).</summary>
        private static int scopedNow;
        /// <summary>The docked scope's F3 line was said this round (once).</summary>
        private static bool dockScopeSaid;

        /// <summary>
        /// 2.22.10 (SPEC-2.22.10 §3.8, selfcheck-10; APPROX A-10.10): while docked to our station and the ship is calm
        /// (<see cref="ShipMode.Gate"/> with <see cref="ShipGate.Calm"/>: the flags while the mode is not live, 2.22.10 recheck 3
        /// r3a-3), a crew sub's upkeep or chore (not the home-port kinds Keep, Deliver and Restock) is
        /// bid on by the bots aboard, not by the bots in the station, as the station's own kinds already scope the bots
        /// aboard. Only when at least one bot outside the station passed the free test, and undone for the offer when none of
        /// those bids (review invariants-3: <see cref="Bid"/> bids again with the station bots): the work never goes unbid because
        /// of it. Life, ship and station work is never scoped. &lt;BoardFixes dockscope="false"&gt;: no scope (every bot that
        /// passes the free test bids, as before 2.22.10). The number left out (0: none). No allocation (compacted in place).
        /// </summary>
        private static int DockScope(in WorkOffer offer)
        {
            if (!Fixes.DockScope.On || candidates.Count < 2 || offer.PinnedTo != 0 || offer.Class < WorkClass.Upkeep) { return 0; }
            var kind = offer.Key.Kind;
            if (kind == WorkKind.Keep || kind == WorkKind.Deliver || kind == WorkKind.Restock) { return 0; }
            if (HomeScope.Station == null || !HomeScope.Joined || !ShipMode.Gate(ShipGate.Calm)) { return 0; }
            var site = Leases.HullOf(offer.SiteHull)?.Submarine;
            if (site == null || !WorldState.IsCrewSub(site)) { return 0; }
            int aboard = 0;
            foreach (var bot in candidates)
            {
                if (!HomeScope.InStation(bot)) { aboard++; }
            }
            if (aboard == 0 || aboard == candidates.Count) { return 0; }
            int keep = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (HomeScope.InStation(candidates[i])) { continue; }
                candidates[keep++] = candidates[i];
            }
            int left = candidates.Count - keep;
            DockScoped += left;
            candidates.RemoveRange(keep, left);
            if (!dockScopeSaid)
            {
                dockScopeSaid = true;
                Journal.Verbose(Journal.Board, $"停靠在自家哨站且平靜：船上的雜事先給船上的人（{offer.Label}：站內 {left} 人不競標；船上沒人能做時站內的人照樣競標）");
            }
            return left;
        }

        /// <summary>
        /// One bidding pass with this need (<paramref name="scope"/>: with the docked scope; <paramref name="stationOnly"/>: only
        /// the bots in our station, the docked scope's second pass); the number of finite bids (-1: a strike stopped it).
        /// </summary>
        private static int BidWith(in WorkOffer offer, KindSpec spec, IReadOnlyList<Character> bots, bool consider, in FreeNeed need, bool scope = true,
            bool stationOnly = false)
        {
            var key = offer.Key;
            candidates.Clear();
            foreach (var bot in bots)
            {
                if (offer.PinnedTo != 0 && bot.ID != offer.PinnedTo) { continue; }
                if (stationOnly && !HomeScope.InStation(bot)) { continue; }
                try { if (Roster.WhyNot(bot, need) == null) { candidates.Add(bot); } }
                catch (Exception e) { Strike(key.Kind, e); return -1; }
            }
            scopedNow = scope ? DockScope(offer) : 0;
            // 2.21.1 (4f, 4d): a bot just handed this task over as stuck ("換人吧") isn't bid again while someone else can.
            if (Leases.AnyStalled && candidates.Count > 1 && candidates.Exists(b => !Leases.StalledRecently(b, key))) { candidates.RemoveAll(b => Leases.StalledRecently(b, key)); }
            rowsNow.Clear();
            pending.Clear();
            int made = 0;
            bool cellsOn = consider;
            if (cellsOn) { passed[key] = Math.Max(candidates.Count, passed.TryGetValue(key, out int was) ? was : 0); }
            foreach (var bot in candidates)
            {
                float seconds;
                try { seconds = spec.Cost != null ? spec.Cost(bot, offer) : SiteSeconds(bot, offer); }
                catch (Exception e) { Strike(key.Kind, e); continue; }
                if (cellsOn)
                {
                    // 2.22.2 (§4): the appraisal and the cell; the rows are made below, once the offer's layer is known.
                    if (!TryAppraise(bot, offer, spec, StakeOf(offer), seconds, out var a)) { return -1; }
                    appraisals[(bot.ID, key)] = a;
                    if (!float.IsNaN(a.Seconds)) { secondsTo[(bot.ID, key)] = a.Seconds; }
                    pending.Add(new BidderCell(bot, a));
                    continue;
                }
                float neutral = ClearingHouse.NeutralBid(offer, seconds);
                if (float.IsNaN(neutral) || float.IsInfinity(neutral)) { continue; }
                secondsTo[(bot.ID, key)] = seconds;
                made++;
                if (!consider)
                {
                    lastBids.Add(new BidRow(bot.ID, key, neutral));
                    continue;
                }
                float personal = Minds.Term(bot, offer, neutral);
                if (float.IsNaN(personal) || float.IsInfinity(personal)) { personal = 0f; }
                rowsNow.Add((bot, neutral, personal));
            }
            if (!consider) { return made; }
            if (cellsOn)
            {
                CellsToRows(offer, Timing.TotalTime);
                made = rowsNow.Count;
            }
            // Who is asked (the mind's answer recorded, journalled and said): nobody while another bot holds the task (it is
            // done; being a bidder isn't being asked), else down the bidders by their bid until one doesn't decline, as an
            // owner asks down its list. The others are asked dry: the verdict shapes the bid, nothing is kept or said (one
            // the plan picks all the same is asked for real at its grant: its cover request, decline or act is its own).
            bool held = Leases.Holder(key)?.Bot != null;
            rowsNow.Sort((a, b) => { int c = (b.Neutral + b.Personal).CompareTo(a.Neutral + a.Personal); return c != 0 ? c : a.Bot.ID.CompareTo(b.Bot.ID); });
            bool deciding = !held && IsOn(key.Kind);
            bool asking = deciding;
            foreach (var (bot, neutral, personal) in rowsNow)
            {
                int alternatives = 0;
                foreach (var other in candidates)
                {
                    if (other != bot && !Minds.Declined(other, key)) { alternatives++; }
                }
                // A shadow kind asks the mind without recording or saying anything (vanilla decides and must hear nothing).
                bool wasDry = Minds.DryRun;
                MindVerdict verdict;
                Minds.DryRun = wasDry || !asking;
                try { verdict = Minds.Consider(bot, offer, alternatives); }
                finally { Minds.DryRun = wasDry; }
                verdicts[(bot.ID, key)] = verdict;
                string reason = verdict.Declines ? Leases.ReasonWords(verdict.Reason) : verdict.Act == MindAct.Volunteer ? "自願" : "";
                var bid = new BidRow(bot.ID, key, neutral, personal, 0, verdict.Declines, verdict.Act == MindAct.Volunteer, reason);
                lastBids.Add(bid);
                boardBids.Add(bid);
                if (!asking)
                {
                    if (deciding) { askedDry[(bot.ID, key)] = alternatives; }
                    continue;
                }
                // Only a kind the board decides speaks (a shadow kind's decline would also ask for cover: vanilla must hear nothing).
                if (verdict.Declines && !Leases.Floor(offer, alternatives)) { VoiceDecline(bot, offer, verdict); }
                if (!verdict.Declines) { asking = false; }
            }
            return made;
        }

        /// <summary>A bid's walk: the chart's seconds to the offer's room (0: no fixed room, e.g. the bot's own need).</summary>
        private static float SiteSeconds(Character bot, in WorkOffer offer)
        {
            var hull = Leases.HullOf(offer.SiteHull);
            return hull == null ? 0f : HullChart.Seconds(bot, hull);
        }

        /// <summary>
        /// A decline is recorded for who/why once per bot and task in <see cref="DeclineVoiceGap"/>. The line itself was said
        /// by Minds.Consider when the decline began (once per hold), the one place a decline speaks.
        /// </summary>
        private static void VoiceDecline(Character bot, in WorkOffer offer, MindVerdict verdict)
        {
            double now = Timing.TotalTime;
            var k = (bot.ID, offer.Key);
            if (declineSaid.TryGetValue(k, out double at) && now - at < DeclineVoiceGap) { return; }
            declineSaid[k] = now;
            Journal.Declined(bot, offer.Label, Leases.ReasonWords(verdict.Reason));
        }

        /// <summary>One grant of the plan: a lease for a kind that is on, a shadow line for one in shadow.</summary>
        private static void Grant(PlanGrant g, IReadOnlyList<Character> bots)
        {
            if (!WorkFeed.TryGet(g.Key, out var entry) || !entry.IsLive) { return; }
            var offer = entry.Offer;
            var kind = g.Key.Kind;
            Character bot = null;
            foreach (var b in bots)
            {
                if (b.ID == g.MemberId) { bot = b; break; }
            }
            if (bot == null) { return; }
            secondsTo.TryGetValue((bot.ID, g.Key), out float seconds);
            if (!IsOn(kind))
            {
                if (!shadowSaid.TryGetValue(g.Key, out int said) || said != bot.ID)
                {
                    shadowSaid[g.Key] = bot.ID;
                    Journal.Note(Journal.Board, $"影子：會給 {bot.Name} {offer.Label}（{seconds:0} 秒到{(g.Drafted ? "，規則指派" : "")}）");
                }
                return;
            }
            var spec = Executor.Spec(kind);
            var need = spec.NeedOf?.Invoke(offer) ?? FreeNeed.For(offer);
            verdicts.TryGetValue((bot.ID, g.Key), out var verdict);
            // Asked only dry while bidding (a bidder above it took the task, the plan gave it this one): asked for real now,
            // before the lease, so its decline is recorded and said and an AskCover or act waits for the grant as anyone's.
            if (askedDry.TryGetValue((bot.ID, g.Key), out int alternatives))
            {
                var real = Minds.Consider(bot, offer, alternatives);
                if (real.Declines && !Leases.Floor(offer, alternatives)) { VoiceDecline(bot, offer, real); }
                if (!g.Drafted) { verdict = real; }
            }
            string reason = $"{(string.IsNullOrEmpty(g.Reason) ? "出價最高" : g.Reason)}（{seconds:0} 秒到）{(g.RunnerUp != 0 ? $"｜次佳：{Journal.NameOf(g.RunnerUp)}" : "")}";
            if (grantLayers.TryGetValue(g.Key, out var layer)) { reason += $"｜{LayerWords(layer)}"; }
            // 2.22.6.1 (H4 logging): a hand-over's line says why the old holder lost it (its block in the clearing's matrix).
            if (g.Holder != 0 && g.Holder != bot.ID && g.HolderWhy.Length > 0) { reason += $"｜原本 {Journal.NameOf(g.Holder)}：{g.HolderWhy}"; }
            var lease = Leases.Award(bot, offer, need, reason, g.Drafted, verdict, out string why);
            if (lease == null) { Journal.Verbose(Journal.Board, $"沒給 {bot.Name} {offer.Label}：{why}"); return; }
            // 2.22.2 (§4.6): the winning cell's appraisal travels with the lease (a bundle's pickup, the actuator's plan).
            if (appraisals.TryGetValue((bot.ID, g.Key), out var won))
            {
                lease.Pickup = won.Pickup;
                lease.Plan = won;
            }
        }

        /// <summary>Forgets the clearing's round memory.</summary>
        private static void ResetClearing()
        {
            boardOffers.Clear();
            allOffers.Clear();
            boardBids.Clear();
            leaseRows.Clear();
            candidates.Clear();
            DockScoped = 0;
            scopedNow = 0;
            dockScopeSaid = false;
            verdicts.Clear();
            askedDry.Clear();
            secondsTo.Clear();
            declineSaid.Clear();
            shadowSaid.Clear();
            declinedSince.Clear();
            grantLayers.Clear();
            holderBlockedSince.Clear();
            graceKeys.Clear();
            ResetCells();
        }

        /// <summary>A layer in words (grant lines, why).</summary>
        internal static string LayerWords(Layer layer) => layer == Layer.Life ? "人命層" : layer == Layer.Ship ? "船層" : "其他層";
    }
}
