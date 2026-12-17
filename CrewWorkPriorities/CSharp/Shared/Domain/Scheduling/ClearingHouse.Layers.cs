// 2.22.2 (K2, SPEC-2.22.2-ADDENDUM §5). Pure: BCL and Domain types only, no game type, no clock. CWP102: no float literal
// here other than 0, 1, 0.5. The layered solve (Life, then Ship, then Rest, each an exact assignment of its own cells) and
// the two helpers the game and the replay runner share (the offer's layer from its cells, a cell as a bid).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The layered solve (2.22.2 §5).</summary>
    internal static partial class ClearingHouse
    {
        /// <summary>The layers in solve order.</summary>
        private static readonly Layer[] LayerOrder = { Layer.Life, Layer.Ship, Layer.Rest };

        /// <summary>
        /// §5: for each layer in order, its tether offers and then its other offers, each one exact Hungarian assignment
        /// (<see cref="Assign"/> through the base clearing) of the bids of the bots not yet committed in this solve, the churn
        /// cap shared by every layer (emergencies exempt as on the base). Each grant that is not a tether commits its bot
        /// (removed from the later layers; a holder kept in an earlier layer counts as granted); a new grant adds its lease row
        /// (Travelling) so the later matrices see what it now holds. <paramref name="layerOf"/>: each offer's layer (missing:
        /// Rest). <paramref name="livesUnit"/>: the Life and Ship cells are in lives (the floor bid is FloorLives there).
        /// APPROX A8: lexicographic by layer; among equally good assignments of a higher layer the one picked by id order may
        /// leave a lower layer worse.
        /// </summary>
        public static ClearingPlan SolveLayered(IReadOnlyList<WorkOffer> offers, IReadOnlyDictionary<WorkKey, Layer> layerOf, IReadOnlyList<MemberRow> members,
            IReadOnlyList<BidRow> bids, IReadOnlyList<LeaseRow> leases, double now, IDictionary<WorkKey, double> declinedSince, Weights w,
            ICollection<WorkKey> graced, bool livesUnit)
        {
            // Ref R10 (idea only): lexicographic, pre-emptive goal programming: each layer optimised exactly, then fixed.
            w ??= Weights.Default;
            var plan = new ClearingPlan();
            var live = new HashSet<WorkKey>();
            var committed = new HashSet<int>();
            var leaseList = leases == null ? new List<LeaseRow>() : new List<LeaseRow>(leases);
            var part = new List<WorkOffer>();
            var open = new List<BidRow>();
            int churn = ChurnCap;
            if (offers != null) { foreach (var o in offers) { live.Add(o.Key); } }
            foreach (var layer in LayerOrder)
            {
                float floor = livesUnit && layer != Layer.Rest ? w.FloorLives : ClearingMatrix.FloorBid;
                var options = new MatrixOptions(floor, graced, w);
                for (int pass = 0; pass < 2; pass++)
                {
                    bool tethers = pass == 0;
                    part.Clear();
                    if (offers != null)
                    {
                        foreach (var o in offers)
                        {
                            if (LayerOf(layerOf, o.Key) != layer || (WorkKinds.HoldOf(o.Key.Kind) == LeaseHold.Tether) != tethers) { continue; }
                            part.Add(o);
                        }
                    }
                    if (part.Count == 0) { continue; }
                    open.Clear();
                    if (bids != null) { foreach (var b in bids) { if (!committed.Contains(b.MemberId)) { open.Add(b); } } }
                    var x = ClearingMatrix.Build(part, members, open, leaseList, now, declinedSince, options);
                    int first = plan.Grants.Count;
                    churn -= Clear(x, plan, Math.Max(0, churn));
                    for (int i = first; i < plan.Grants.Count; i++)
                    {
                        plan.Layers.Add(layer);
                        Commit(x, plan.Grants[i], committed, leaseList, now);
                    }
                }
            }
            DropStale(declinedSince, live);
            return plan;
        }

        /// <summary>
        /// A grant of the layered solve: its bot is committed unless the grant is a tether (held beside one exclusive task,
        /// as the base's tether-first rule); a grant to a bot that didn't hold it adds its lease row.
        /// </summary>
        private static void Commit(ClearingMatrix x, in PlanGrant g, HashSet<int> committed, List<LeaseRow> leaseList, double now)
        {
            var key = g.Key;
            int o = Array.FindIndex(x.Offers, w => w.Key.Equals(key));
            if (o < 0) { return; }
            var hold = WorkKinds.HoldOf(key.Kind);
            if (hold != LeaseHold.Tether) { committed.Add(g.MemberId); }
            if (x.Holders[o].Contains(g.MemberId)) { return; }
            leaseList.Add(new LeaseRow(key, g.MemberId, x.Offers[o].Class, hold, LeaseState.Travelling, now, now, LeaseRules.WorthOf(x.Offers[o], Horizon)));
        }

        /// <summary>An offer's layer in the map (missing: Rest).</summary>
        private static Layer LayerOf(IReadOnlyDictionary<WorkKey, Layer> layerOf, WorkKey key) =>
            layerOf != null && layerOf.TryGetValue(key, out var l) ? l : Layer.Rest;

        /// <summary>
        /// §4.3: the layer an offer competes in this solve: its stake's, except that a Life or Ship offer whose gain is at or
        /// below LayerEpsilon for every feasible cell (no bot gains lives by doing it now) competes in Rest with its points.
        /// <paramref name="gains"/>: the feasible cells' gains (none: the stake's layer).
        /// </summary>
        public static Layer LayerOf(in Stake stake, IReadOnlyList<float> gains, Weights w)
        {
            if (stake.Layer == Layer.Rest || gains == null || gains.Count == 0) { return stake.Layer; }
            w ??= Weights.Default;
            foreach (float g in gains) { if (g > w.LayerEpsilon) { return stake.Layer; } }
            return Layer.Rest;
        }

        /// <summary>
        /// The cells of one offer's bidders and the offer's layer this solve (§4.3), shared by the board and the replay runner:
        /// each cell by <see cref="Value.Cell(in WorkOffer, in Stake, in Appraisal, Weights, float, float, bool)"/> without its
        /// personal term; when no feasible cell gains lives (<see cref="LayerOf(in Stake, IReadOnlyList{float}, Weights)"/>)
        /// every cell again in the Rest layer. <paramref name="into"/> gets one cell per appraisal, in order.
        /// </summary>
        public static Layer CellsOf(in WorkOffer offer, in Stake stake, IReadOnlyList<Appraisal> appraisals, bool lost, Weights w, List<CellTerms> into)
        {
            w ??= Weights.Default;
            into.Clear();
            var gains = new List<float>();
            // The offer's best feasible arrival: the shared baseline of "H later" (2.22.2 review fix, see Value.Cell).
            float bestTau = float.PositiveInfinity;
            for (int i = 0; i < appraisals.Count; i++)
            {
                var cell = Value.Cell(offer, stake, appraisals[i], w, 0f, 0f, lost);
                into.Add(cell);
                if (cell.Block == null && !float.IsNegativeInfinity(cell.Total)) { bestTau = Math.Min(bestTau, Math.Max(0f, appraisals[i].Seconds)); }
            }
            if (stake.Layer != Layer.Rest && !float.IsInfinity(bestTau))
            {
                for (int i = 0; i < appraisals.Count; i++)
                {
                    if (into[i].Block != null) { continue; }
                    into[i] = Value.Cell(offer, stake, appraisals[i], w, 0f, 0f, lost, bestTau);
                    if (!float.IsNegativeInfinity(into[i].Total)) { gains.Add(into[i].Gain); }
                }
            }
            var layer = LayerOf(stake, gains, w);
            if (layer == stake.Layer) { return layer; }
            var rest = Stakes.InRest(stake);
            for (int i = 0; i < appraisals.Count; i++) { into[i] = Value.Cell(offer, rest, appraisals[i], w, 0f, 0f, lost); }
            return layer;
        }

        /// <summary>
        /// A cell as the clearing's bid: in the Rest layer the personal term stays apart (the bid's Personal, as on the base);
        /// in the Life and Ship layers the whole cell is the neutral part (a mind acts there only through its decline).
        /// </summary>
        public static BidRow BidOf(int memberId, WorkKey key, in CellTerms cell, bool declined, bool volunteer, string reason) =>
            cell.Layer == Layer.Rest
                ? new BidRow(memberId, key, cell.Total - cell.Personal, cell.Personal, 0, declined, volunteer, reason)
                : new BidRow(memberId, key, cell.Total, 0f, 0, declined, volunteer, reason);
    }
}
