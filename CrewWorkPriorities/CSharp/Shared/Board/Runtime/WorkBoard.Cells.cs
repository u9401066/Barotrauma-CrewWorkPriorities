// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §4, §5). The board's side of the cost model: each bidder's appraisal of an offer (the
// kind's own Appraise, else the shared one: the walk from the path cache, the risk terms from the hazard map), the offer's
// stake, the cell (Domain Value.Cell), the offer's layer this solve, and the record of every cell for cwp_board why, the dead
// letters, the recorder and the replay. With <BoardFixes lives layers risk> all off nothing here runs (the base bids).
using Barotrauma;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cells of the cost model (2.22.2 §4.3) as the clearing's bids.</summary>
    internal static partial class WorkBoard
    {
        /// <summary>One bidder's cell before it becomes a bid (reused per offer).</summary>
        private readonly struct BidderCell
        {
            /// <summary>The bot.</summary>
            public readonly Character Bot;
            /// <summary>Its appraisal.</summary>
            public readonly Appraisal Appraisal;
            /// <summary>The base neutral bid (points), the cell when lives is off.</summary>
            public readonly float Neutral;

            /// <summary>A pending cell.</summary>
            public BidderCell(Character bot, in Appraisal appraisal, float neutral)
            {
                Bot = bot;
                Appraisal = appraisal;
                Neutral = neutral;
            }
        }

        /// <summary>The cost model shapes this tick's bids (any of &lt;BoardFixes lives layers risk&gt;).</summary>
        private static bool economy;
        /// <summary>Every bidder's cell this solve, blocked ones included (why, dead letters, the recorder).</summary>
        private static readonly Dictionary<(int, WorkKey), CellTerms> cells = new Dictionary<(int, WorkKey), CellTerms>();
        /// <summary>Every bidder's appraisal this solve.</summary>
        private static readonly Dictionary<(int, WorkKey), Appraisal> appraisals = new Dictionary<(int, WorkKey), Appraisal>();
        /// <summary>Each offer's resolved stake this solve.</summary>
        private static readonly Dictionary<WorkKey, Stake> stakes = new Dictionary<WorkKey, Stake>();
        /// <summary>Each board offer's layer this solve (the stake's, or Rest when no bot gains lives by doing it now).</summary>
        private static readonly Dictionary<WorkKey, Layer> layers = new Dictionary<WorkKey, Layer>();
        /// <summary>How many bots passed each offer's free test this solve (the dead letters' "nobody free").</summary>
        private static readonly Dictionary<WorkKey, int> passed = new Dictionary<WorkKey, int>();
        /// <summary>The bidders of one offer with their appraisal (reused).</summary>
        private static readonly List<BidderCell> pending = new List<BidderCell>();
        /// <summary>The appraisals of one offer's bidders, in order (reused).</summary>
        private static readonly List<Appraisal> offerAppraisals = new List<Appraisal>();
        /// <summary>The cells of one offer's bidders, in order (reused).</summary>
        private static readonly List<CellTerms> offerCells = new List<CellTerms>();
        /// <summary>The people aboard this solve (the stakes' nAboard).</summary>
        private static int aboard;
        /// <summary>The earliest game time a live offer's chance starts to fall at its best bidder's arrival (§7.2 b).</summary>
        private static double knee = double.PositiveInfinity;

        /// <summary>Every bidder's cell of the last solve (cwp_board why, the live check).</summary>
        internal static IReadOnlyDictionary<(int, WorkKey), CellTerms> LastCells => cells;
        /// <summary>Every bidder's appraisal of the last solve.</summary>
        internal static IReadOnlyDictionary<(int, WorkKey), Appraisal> LastAppraisals => appraisals;
        /// <summary>Each board offer's layer in the last solve.</summary>
        internal static IReadOnlyDictionary<WorkKey, Layer> LastLayers => layers;
        /// <summary>Each offer's stake in the last solve.</summary>
        internal static IReadOnlyDictionary<WorkKey, Stake> LastStakes => stakes;
        /// <summary>The people aboard at the last solve.</summary>
        internal static int LastAboard => aboard;

        /// <summary>Starts a solve's cells: the switches read once, the memory of the last solve dropped.</summary>
        private static void BeginCells()
        {
            economy = Fixes.Lives.On || Fixes.Layers.On || Fixes.Risk.On;
            cells.Clear();
            appraisals.Clear();
            stakes.Clear();
            layers.Clear();
            passed.Clear();
            knee = double.PositiveInfinity;
            aboard = economy ? HazardMap.Aboard() : 0;
        }

        /// <summary>The offer's stake this solve (the publisher's, else Stakes.Default; cached per key).</summary>
        private static Stake StakeOf(in WorkOffer offer)
        {
            if (stakes.TryGetValue(offer.Key, out var s)) { return s; }
            s = Stakes.Resolve(offer, aboard);
            stakes[offer.Key] = s;
            return s;
        }

        /// <summary>
        /// One bidder's appraisal (§4.6): the kind's own Appraise when it has one, else <paramref name="seconds"/> (the kind's
        /// Cost, or the walk to its room from the path cache, running for Life and Ship work: APPROX A7) with the shared risk,
        /// absence and stock terms. A failing Appraise strikes the kind as any spec callback (not from the shadow appraisal: <paramref name="strike"/> false).
        /// </summary>
        private static bool TryAppraise(Character bot, in WorkOffer offer, KindSpec spec, in Stake stake, float seconds, out Appraisal a, bool strike = true)
        {
            a = default;
            // 2.22.2 review fix (§4.7): the failure memory blocks the cell for every board kind (the grant's Award never asked
            // it, so a boarding hand pulled out as too dangerous was given the same key at the next solve). Not its holder.
            if (Leases.Holder(offer.Key)?.Bot != bot && FailMemory.Holds(bot, offer.Key, Timing.TotalTime) is string kept)
            {
                a = Appraisal.Blocked(kept);
                return true;
            }
            if (spec.Appraise != null)
            {
                try { a = Shared(bot, offer, stake, spec.Appraise(bot, offer)); return true; }
                catch (Exception e)
                {
                    if (strike) { Strike(offer.Key.Kind, e); }
                    return false;
                }
            }
            bool running = stake.Layer != Layer.Rest;
            bool exact = false;
            float tau = seconds;
            // 2.22.2 review (runtime-9): one cache lookup per bidder, for the walk and the risk both.
            bool found = false;
            PathCache.Route route = null;
            float speed = 0f;
            if (spec.Cost == null && offer.SiteHull > 0)
            {
                route = PathCache.Find(bot, offer.SiteHull, running, out float leg, out speed);
                found = true;
                float walk = PathCache.Seconds(route, leg, speed);
                if (!float.IsNaN(walk)) { tau = walk; exact = true; }
            }
            if (!Fixes.Risk.On || offer.SiteHull <= 0)
            {
                a = new Appraisal(tau, exact, 0f, default, 0f, 0f);
                return true;
            }
            bool fireWork = offer.Key.Kind == WorkKind.FireTeam;
            string block;
            var parts = found ? HazardMap.Appraise(bot, offer.SiteHull, stake.WorkSeconds, fireWork, route, speed, out block)
                : HazardMap.Appraise(bot, offer.SiteHull, stake.WorkSeconds, running, fireWork, out block);
            float risk = Risk.Total(parts, HazardMap.CapabilityLives(bot));
            float away = float.IsInfinity(tau) || float.IsNaN(tau) ? 0f : HazardMap.Absence(bot, offer.Key.Kind, tau, stake.WorkSeconds);
            a = new Appraisal(tau, exact, risk, parts, away, HazardMap.Stock(stake.Uses), 0, block);
            return true;
        }

        /// <summary>
        /// 2.22.2 review (spec-1, §4.4): a kind's own appraisal gets the shared terms the default path adds (risk on): the
        /// sole-skill surcharge on R (Risk.Total with HazardMap.CapabilityLives, when the kind's R is the plain combination
        /// of its terms), the absence cost O and the stock cost C, each only when the kind left it at 0.
        /// </summary>
        private static Appraisal Shared(Character bot, in WorkOffer offer, in Stake stake, Appraisal a)
        {
            if (!a.Feasible || !Fixes.Risk.On) { return a; }
            float plain = Risk.Combine(a.Parts);
            float risk = a.Risk > 0f && Math.Abs(a.Risk - plain) < 1e-4f ? Risk.Total(a.Parts, HazardMap.CapabilityLives(bot)) : a.Risk;
            float tau = a.Seconds;
            float away = a.Opportunity > 0f || float.IsInfinity(tau) || float.IsNaN(tau) ? a.Opportunity
                : HazardMap.Absence(bot, offer.Key.Kind, tau, stake.WorkSeconds);
            float stock = a.Resources > 0f ? a.Resources : HazardMap.Stock(stake.Uses);
            if (risk == a.Risk && away == a.Opportunity && stock == a.Resources) { return a; }
            return new Appraisal(a.Seconds, a.ExactPath, risk, a.Parts, away, stock, a.Pickup, a.Block);
        }

        /// <summary>
        /// A cell with &lt;BoardFixes lives&gt; off: the base neutral bid in the stake's layer (the appraisal's hard block and,
        /// with risk on, the class's cap still apply). The personal term is added by the caller.
        /// </summary>
        private static CellTerms BaseCell(in WorkOffer offer, in Stake stake, in Appraisal a, float neutral)
        {
            var w = Weights.Default;
            var t = new CellTerms
            {
                Layer = stake.Layer,
                Risk = a.Risk,
                Parts = a.Parts,
                Opp = a.Opportunity,
                Res = a.Resources,
                Points = offer.Value,
                Block = a.Block,
                Total = float.NegativeInfinity,
            };
            if (t.Block != null) { return t; }
            if (float.IsNaN(neutral) || float.IsInfinity(neutral)) { t.Block = Value.NoWay; return t; }
            if (Fixes.Risk.On && !Risk.WithinCap(offer.Class, a.Risk, stake.Lives * stake.Q, w, out string why)) { t.Block = why; return t; }
            t.Total = neutral;
            return t;
        }

        /// <summary>
        /// §4.3 "already lost": the Life or Ship offer's target is gone (a dead or removed character, a removed item); every
        /// cell with a risk is then infeasible.
        /// </summary>
        private static bool Lost(in WorkOffer offer)
        {
            if (offer.Class > WorkClass.Ship || offer.Key.Target <= 0 || offer.Key.Target > ushort.MaxValue) { return false; }
            var e = Entity.FindEntityByID((ushort)offer.Key.Target);
            return e switch
            {
                Character c => c.IsDead || c.Removed,
                Item i => i.Removed,
                _ => false,
            };
        }

        /// <summary>
        /// The cells of one offer's bidders become its rows: the layer (demoted to Rest when no feasible cell gains lives,
        /// §4.3; the cells then recomputed in points), the personal term (Rest layer only), and the bid's neutral part
        /// (with &lt;BoardFixes layers&gt; off a Life/Ship cell is converted to points, APPROX: one matrix then mixes them).
        /// </summary>
        private static void CellsToRows(in WorkOffer offer, double now)
        {
            var key = offer.Key;
            var w = Weights.Default;
            var stake = StakeOf(offer);
            Layer layer;
            offerCells.Clear();
            if (Fixes.Lives.On)
            {
                offerAppraisals.Clear();
                foreach (var p in pending) { offerAppraisals.Add(p.Appraisal); }
                layer = ClearingHouse.CellsOf(offer, stake, offerAppraisals, Lost(offer), w, offerCells);
            }
            else
            {
                layer = stake.Layer;
                foreach (var p in pending) { offerCells.Add(BaseCell(offer, stake, p.Appraisal, p.Neutral)); }
            }
            layers[key] = layer;
            float best = float.PositiveInfinity;
            for (int i = 0; i < pending.Count; i++)
            {
                var p = pending[i];
                var cell = offerCells[i];
                cells[(p.Bot.ID, key)] = cell;
                if (cell.Block != null || float.IsNegativeInfinity(cell.Total)) { continue; }
                float personal = 0f;
                if (layer == Layer.Rest)
                {
                    personal = Minds.Term(p.Bot, offer, cell.Total);
                    if (float.IsNaN(personal) || float.IsInfinity(personal)) { personal = 0f; }
                }
                cell.Personal = personal;
                cell.Total += personal;
                cells[(p.Bot.ID, key)] = cell;
                float neutral = cell.Total - personal;
                if (!Fixes.Layers.On && Fixes.Lives.On && layer != Layer.Rest) { neutral *= w.PointsPerLife; }
                rowsNow.Add((p.Bot, neutral, personal));
                best = Math.Min(best, p.Appraisal.Seconds);
            }
            // §7.2 b: the solve runs again when the best arrival's chance starts to fall. From the stake's layer (2.22.2 review
            // fix): an offer still in its Life/Ship layer is already past its knee; the one demoted to Rest because waiting
            // costs nothing yet is the one whose knee lies ahead.
            if (stake.Layer != Layer.Rest && !float.IsInfinity(best))
            {
                float k = Value.Knee(offer, best, stake.WorkSeconds, w.LaterBy(stake.Layer), w);
                if (k > 0f && !float.IsInfinity(k)) { knee = Math.Min(knee, now + k); }
            }
        }

        /// <summary>Forgets the cells (round start).</summary>
        private static void ResetCells()
        {
            cells.Clear();
            appraisals.Clear();
            stakes.Clear();
            layers.Clear();
            passed.Clear();
            pending.Clear();
            offerAppraisals.Clear();
            offerCells.Clear();
            aboard = 0;
            knee = double.PositiveInfinity;
            HazardMap.ResetFacts();
        }
    }
}
