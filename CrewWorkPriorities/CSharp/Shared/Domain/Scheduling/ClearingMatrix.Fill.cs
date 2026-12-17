// 2.21.0 (WP1). Pure: BCL only, no game type, no clock. How each cell of the clearing's matrix is opened or closed.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The cells: Admit's rules in matrix form, the declines and the floor, the holders' stick and tenure.</summary>
    internal sealed partial class ClearingMatrix
    {
        /// <summary>
        /// Fills the columns and cells: per bot its live exclusive or reserve lease and its tether; per (bot, offer) the
        /// admission (<see cref="AdmitBlock"/>), then the decline policy (honoured while another feasible bidder hasn't
        /// declined and the offer isn't <see cref="WorkOffer.NoDecline"/>; every feasible bidder declined: the floor drafts
        /// after <see cref="FloorCritical"/> / <see cref="FloorOther"/> seconds, at once on work nobody may decline with three
        /// bots or fewer; chores never), then the holders' tenure, then the values (stick for the holder's own task).
        /// </summary>
        private void Fill(Dictionary<(int, WorkKey, int), BidRow> bidOf, IReadOnlyList<LeaseRow> leases, Dictionary<WorkKey, int> offerIndex,
            double now, IDictionary<WorkKey, double> declinedSince, MatrixOptions options)
        {
            int rows = Members.Length, offers = Offers.Length, col = 0;
            for (int o = 0; o < offers; o++)
            {
                Holders[o] = new List<int>();
                for (int s = 0; s < Offers[o].MaxHands; s++) { ColumnOffer[col] = o; ColumnSlot[col] = s; col++; }
            }
            for (int r = 0; r < rows; r++) { ColumnOffer[col] = -1; ColumnSlot[col] = r; col++; }

            var rowOf = new Dictionary<int, int>();
            for (int r = 0; r < rows; r++) { rowOf[Members[r]] = r; }
            var hasC = new bool[rows];
            var cur = new LeaseRow[rows];
            var hasT = new bool[rows];
            var teth = new LeaseRow[rows];
            var own = new Dictionary<(int, int), LeaseRow>();
            if (leases != null)
            {
                foreach (var l in leases)
                {
                    if (offerIndex.TryGetValue(l.Key, out int oi) && l.Hold != LeaseHold.Pinned && l.State != LeaseState.Parked && l.State != LeaseState.Relieving)
                    {
                        if (!Holders[oi].Contains(l.MemberId)) { Holders[oi].Add(l.MemberId); }
                        own[(l.MemberId, oi)] = l;
                    }
                    if (!rowOf.TryGetValue(l.MemberId, out int r)) { continue; }
                    if (l.Hold == LeaseHold.Tether) { if (!hasT[r]) { hasT[r] = true; teth[r] = l; } }
                    else if ((l.Hold == LeaseHold.Exclusive || l.Hold == LeaseHold.Reserve) && (!hasC[r] || Better(l, cur[r]))) { hasC[r] = true; cur[r] = l; }
                }
            }
            foreach (var list in Holders) { list.Sort(); }

            // The bids per (bot, offer), and who could take each offer without a tether (Admit's "alternatives").
            var first = new BidRow?[rows, offers];
            var untethered = new int[offers];
            for (int r = 0; r < rows; r++)
            {
                for (int o = 0; o < offers; o++)
                {
                    for (int s = 0; s < Offers[o].MaxHands && first[r, o] == null; s++)
                    {
                        if (bidOf.TryGetValue((Members[r], Offers[o].Key, s), out var b)) { first[r, o] = b; }
                    }
                    if (first[r, o] is BidRow fb && !fb.Declined && Finite(fb.Total) && !hasT[r]) { untethered[o]++; }
                }
            }

            // Admission, ignoring declines.
            var feasible = new int[offers];
            var willing = new int[offers];
            for (int r = 0; r < rows; r++)
            {
                for (int o = 0; o < offers; o++)
                {
                    var offer = Offers[o];
                    Block why;
                    if (!(first[r, o] is BidRow b) || !Finite(b.Total)) { why = Block.NoBid; }
                    else if (offer.PinnedTo != 0 && offer.PinnedTo != Members[r]) { why = Block.Pinned; }
                    else { why = AdmitBlock(offer, hasC[r], cur[r], hasT[r], teth[r], untethered[o], now); }
                    Why[r, o] = why;
                    if (why != Block.None) { continue; }
                    feasible[o]++;
                    if (!first[r, o].Value.Declined) { willing[o]++; }
                    else { Reasons[(Members[r], offer.Key)] = first[r, o].Value.Reason; }
                }
            }

            // Declines and the floor.
            var floor = new bool[rows, offers];
            for (int o = 0; o < offers; o++)
            {
                var key = Offers[o].Key;
                AllDeclined[o] = feasible[o] > 0 && willing[o] == 0;
                if (declinedSince == null) { DeclinedFor[o] = AllDeclined[o] ? float.PositiveInfinity : 0f; }
                else if (!AllDeclined[o]) { declinedSince.Remove(key); }
                else if (declinedSince.TryGetValue(key, out double since)) { DeclinedFor[o] = (float)Math.Max(0.0, now - since); }
                else { declinedSince[key] = now; }
            }
            // Keys of offers that are gone are dropped by Solve (it builds one matrix per lease hold, each sees only its offers).
            for (int r = 0; r < rows; r++)
            {
                for (int o = 0; o < offers; o++)
                {
                    if (Why[r, o] != Block.None || !first[r, o].Value.Declined) { continue; }
                    var offer = Offers[o];
                    if (willing[o] > 0) { Why[r, o] = offer.NoDecline ? Block.None : Block.Declined; continue; }
                    bool due = offer.NoDecline ? Bots <= SmallFloorCrew || DeclinedFor[o] >= FloorCritical
                        : offer.Class != WorkClass.Chore && DeclinedFor[o] >= FloorOther;
                    if (due) { floor[r, o] = true; } else { Why[r, o] = Block.Waiting; }
                }
            }

            // A holder inside its tenure keeps its task (no transfer inside a lease's minimum tenure, outside emergencies).
            for (int o = 0; o < offers; o++)
            {
                if (LeaseRules.Emergency(Offers[o]) || Holders[o].Count < Offers[o].MaxHands) { continue; }
                bool keep = false;
                foreach (int h in Holders[o])
                {
                    if (rowOf.TryGetValue(h, out int hr) && Why[hr, o] == Block.None && own.TryGetValue((h, o), out var hl)
                        && now - hl.GrantedAt < LeaseRules.MinTenure(hl.Class)) { keep = true; }
                }
                if (!keep) { continue; }
                for (int r = 0; r < rows; r++)
                {
                    if (Why[r, o] == Block.None && !Holders[o].Contains(Members[r])) { Why[r, o] = Block.Held; }
                }
            }
            // 2.22.2 (§22 fix 2): a holder whose own cell went blocked keeps its column for the grace the caller counts.
            Grace(options);

            // The values.
            for (int c = 0; c < ColumnOffer.Length; c++)
            {
                int o = ColumnOffer[c];
                for (int r = 0; r < rows; r++)
                {
                    Raw[r, c] = float.NaN;
                    Value[r, c] = float.NegativeInfinity;
                    if (o < 0) { if (ColumnSlot[c] == r) { Value[r, c] = 0f; } continue; }
                    BidRow? bid = bidOf.TryGetValue((Members[r], Offers[o].Key, ColumnSlot[c]), out var exact) ? exact : first[r, o];
                    if (!(bid is BidRow b)) { continue; }
                    Raw[r, c] = b.Total;
                    if (Why[r, o] != Block.None) { continue; }
                    float v = options.Share(b.Total, ColumnSlot[c]);
                    if (b.Declined) { Drafted[r, c] = true; }
                    if (floor[r, o]) { v = Math.Max(v, options.FloorBid); }
                    if (own.TryGetValue((Members[r], o), out var held)) { v += LeaseRules.Stick(held.State) * Math.Abs(b.Total); }
                    Value[r, c] = v;
                }
            }
        }

        /// <summary>
        /// Admit's rules (IMPL.md 3.4) for a bot that doesn't hold this task: a tether goes only to an untethered bot whose
        /// current lease is less important; a tethered bot takes no far work but a life nobody untethered can save; a
        /// standby needs a free bot and a bot on standby yields only to Life, Ship and work for a player; outside an emergency a lease inside
        /// its tenure is kept; the task must be worth more than the current lease with its stick.
        /// </summary>
        private static Block AdmitBlock(in WorkOffer offer, bool hasC, in LeaseRow cur, bool hasT, in LeaseRow teth, int untethered, double now)
        {
            LeaseHold hold = WorkKinds.HoldOf(offer.Key.Kind);
            if (hold == LeaseHold.Pinned) { return Block.None; }
            bool ownC = hasC && cur.Key.Equals(offer.Key);
            if (hold == LeaseHold.Tether)
            {
                if (hasT) { return teth.Key.Equals(offer.Key) ? Block.None : Block.Busy; }
                return hasC && !ownC && !(offer.Class < cur.Class) ? Block.Busy : Block.None;
            }
            if (hasT && (offer.Needs & WorkNeeds.Far) != 0 && !(offer.Class == WorkClass.Life && untethered == 0)) { return Block.Tether; }
            if (!hasC || ownC) { return Block.None; }
            if (hold == LeaseHold.Reserve) { return Block.Reserve; }
            if (cur.Hold == LeaseHold.Reserve) { return LeaseRules.BreaksReserve(offer) ? Block.None : Block.Reserve; }
            if (!LeaseRules.SkipsTenure(offer) && now - cur.GrantedAt < LeaseRules.MinTenure(cur.Class)) { return Block.Tenure; }
            return LeaseRules.WorthOf(offer, ClearingHouse.Horizon) > LeaseRules.HeldWorth(cur) ? Block.None : Block.Busy;
        }

        /// <summary>Of two exclusive leases of one bot (an invariant break), the one that counts: not parked first, then the higher worth.</summary>
        private static bool Better(in LeaseRow a, in LeaseRow b)
        {
            bool pa = a.State == LeaseState.Parked, pb = b.State == LeaseState.Parked;
            if (pa != pb) { return pb; }
            return LeaseRules.HeldWorth(a) > LeaseRules.HeldWorth(b);
        }

        /// <summary>A real number (not NaN, not infinite).</summary>
        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// Keeps <paramref name="row"/> on offer <paramref name="offer"/> for this solve (the churn cap): its other offers
        /// closed, the offer's slots closed to every other bot (marked <see cref="Block.Held"/>).
        /// </summary>
        public void Pin(int row, int offer)
        {
            for (int c = 0; c < ColumnOffer.Length; c++)
            {
                int o = ColumnOffer[c];
                if (o == offer)
                {
                    for (int r = 0; r < Members.Length; r++) { if (r != row) { Value[r, c] = float.NegativeInfinity; } }
                }
                else if (o >= 0) { Value[row, c] = float.NegativeInfinity; }
            }
            for (int r = 0; r < Members.Length; r++) { if (r != row && Why[r, offer] == Block.None) { Why[r, offer] = Block.Held; } }
        }

        /// <summary>The best open cell of a row for an offer (-infinity when none).</summary>
        public float Best(int row, int offer)
        {
            float best = float.NegativeInfinity;
            for (int c = 0; c < ColumnOffer.Length; c++) { if (ColumnOffer[c] == offer && Value[row, c] > best) { best = Value[row, c]; } }
            return best;
        }

        /// <summary>The row of a member id (-1: not a row).</summary>
        public int RowOf(int memberId) => Array.BinarySearch(Members, memberId) is int i && i >= 0 ? i : -1;
    }
}
