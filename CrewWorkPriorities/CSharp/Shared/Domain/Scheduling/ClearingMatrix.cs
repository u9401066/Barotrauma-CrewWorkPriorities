// 2.21.0 (WP1). Pure: BCL only, no game type, no clock. The clearing's matrix (IMPL.md 3.3, rev 2): rows = the bots with a
// bid (by member id), columns = every slot of every offer (by key, then slot) plus one idle column per bot. Solve and the
// smoke checks build it the same way.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The clearing house's matrix for one solve: each cell is a bot's bid for a slot (the holder's own task raised by its
    /// stick), or closed (-infinity) with the reason: no bid, a decline that is honoured, a floor still waiting, the bot's
    /// own lease worth more or inside its tenure, the tether, the reserve, another holder's tenure. Declined bids are taken
    /// anyway (a draft) on work nobody may decline, and by the floor once every feasible bidder has declined long enough.
    /// </summary>
    internal sealed partial class ClearingMatrix
    {
        /// <summary>Why a cell is closed (None: open).</summary>
        public enum Block
        {
            /// <summary>Open.</summary>
            None,
            /// <summary>The bot made no bid for it (not free, can't do it, no way there).</summary>
            NoBid,
            /// <summary>Someone else's own need.</summary>
            Pinned,
            /// <summary>The bot declined and someone else can take it.</summary>
            Declined,
            /// <summary>Every feasible bot declined; the floor waits before it drafts.</summary>
            Waiting,
            /// <summary>The bot's own lease is worth more (with its stick), or the bot is already tethered.</summary>
            Busy,
            /// <summary>The bot's own lease is inside its minimum tenure.</summary>
            Tenure,
            /// <summary>Far work for a tethered bot.</summary>
            Tether,
            /// <summary>The bot is kept free on standby (or the offer is a standby and the bot is busy).</summary>
            Reserve,
            /// <summary>Its holder keeps it (inside the holder's tenure, or the churn cap).</summary>
            Held,
        }

        /// <summary>Seconds every feasible bidder must have declined before the floor drafts on work nobody may decline (crews over three bots).</summary>
        public const float FloorCritical = 2f;
        /// <summary>Seconds every feasible bidder must have declined before the floor drafts on other work (not chores).</summary>
        public const float FloorOther = 10f;
        /// <summary>The least a drafted cell is worth (so the floor beats staying idle).</summary>
        public const float FloorBid = 1f;
        /// <summary>A crew this small (bots) drafts on work nobody may decline in the same tick.</summary>
        public const int SmallFloorCrew = 3;

        /// <summary>Row → member id (ascending).</summary>
        public readonly int[] Members;
        /// <summary>The offers, distinct by key, ordered by key.</summary>
        public readonly WorkOffer[] Offers;
        /// <summary>Column → offer index (-1: an idle column).</summary>
        public readonly int[] ColumnOffer;
        /// <summary>Column → slot of its offer (an idle column: its row).</summary>
        public readonly int[] ColumnSlot;
        /// <summary>The cells the assignment maximises (-infinity: closed).</summary>
        public readonly float[,] Value;
        /// <summary>The bid's total behind each cell (NaN: no bid).</summary>
        public readonly float[,] Raw;
        /// <summary>The cell takes a declined bid anyway (a draft).</summary>
        public readonly bool[,] Drafted;
        /// <summary>Why each row's cells for each offer are closed.</summary>
        public readonly Block[,] Why;
        /// <summary>Each offer's non-parked holders (member ids).</summary>
        public readonly List<int>[] Holders;
        /// <summary>Every feasible bidder of the offer declined.</summary>
        public readonly bool[] AllDeclined;
        /// <summary>For how long every feasible bidder has declined the offer (seconds; +infinity when the caller keeps no times).</summary>
        public readonly float[] DeclinedFor;
        /// <summary>Bots on the crew (not players, not down): the floor's "three or fewer".</summary>
        public readonly int Bots;
        /// <summary>The words of each decline, by (member id, key).</summary>
        public readonly Dictionary<(int, WorkKey), string> Reasons = new Dictionary<(int, WorkKey), string>();

        /// <summary>The empty matrix shape (filled by <see cref="Build"/>).</summary>
        private ClearingMatrix(int[] members, WorkOffer[] offers, int slots, int bots)
        {
            Members = members;
            Offers = offers;
            Bots = bots;
            int rows = members.Length, cols = slots + rows;
            ColumnOffer = new int[cols];
            ColumnSlot = new int[cols];
            Value = new float[rows, cols];
            Raw = new float[rows, cols];
            Drafted = new bool[rows, cols];
            Why = new Block[rows, offers.Length];
            Holders = new List<int>[offers.Length];
            AllDeclined = new bool[offers.Length];
            DeclinedFor = new float[offers.Length];
        }

        /// <summary>The idle column of a row.</summary>
        public int IdleColumn(int row) => ColumnOffer.Length - Members.Length + row;

        /// <summary>
        /// Builds the matrix (IMPL.md 3.3): <paramref name="declinedSince"/> holds, per key, since when every feasible bidder
        /// has declined; it is the caller's state between solves and its entries for these offers are updated here (the
        /// keys of offers that are gone are dropped by ClearingHouse.Solve;
        /// null: no times kept, the floor drafts at once).
        /// </summary>
        public static ClearingMatrix Build(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, double now, IDictionary<WorkKey, double> declinedSince) =>
            Build(offers, members, bids, leases, now, declinedSince, MatrixOptions.Base);

        /// <summary>
        /// 2.22.2 (K2): <see cref="Build(IReadOnlyList{WorkOffer}, IReadOnlyList{MemberRow}, IReadOnlyList{BidRow}, IReadOnlyList{LeaseRow}, double, IDictionary{WorkKey, double})"/>
        /// with the layered solve's options: the floor bid in the layer's unit, the holders' grace, the team shares
        /// (<see cref="MatrixOptions.Base"/> is the base matrix exactly).
        /// </summary>
        public static ClearingMatrix Build(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, double now, IDictionary<WorkKey, double> declinedSince, MatrixOptions options)
        {
            var offerList = new List<WorkOffer>();
            var offerIndex = new Dictionary<WorkKey, int>();
            if (offers != null)
            {
                foreach (var o in offers)
                {
                    if (o.Key.IsEmpty || offerIndex.ContainsKey(o.Key)) { continue; }
                    offerIndex[o.Key] = 0;
                    offerList.Add(o);
                }
            }
            offerList.Sort((a, b) => KeyOrder(a.Key, b.Key));
            for (int i = 0; i < offerList.Count; i++) { offerIndex[offerList[i].Key] = i; }

            var assignable = new HashSet<int>();
            var seen = new HashSet<int>();
            int bots = 0;
            if (members != null)
            {
                foreach (var m in members)
                {
                    if (!seen.Add(m.Id)) { continue; }
                    if (!m.IsPlayer && m.Fitness != MemberFitness.Down) { bots++; }
                    if (m.Assignable) { assignable.Add(m.Id); }
                }
            }
            var bidOf = new Dictionary<(int, WorkKey, int), BidRow>();
            var rowIds = new SortedSet<int>();
            if (bids != null)
            {
                foreach (var b in bids)
                {
                    if (!assignable.Contains(b.MemberId) || !offerIndex.ContainsKey(b.Key)) { continue; }
                    if (bidOf.ContainsKey((b.MemberId, b.Key, b.Slot))) { continue; }
                    bidOf[(b.MemberId, b.Key, b.Slot)] = b;
                    rowIds.Add(b.MemberId);
                }
            }
            int slots = 0;
            foreach (var o in offerList) { slots += o.MaxHands; }
            var x = new ClearingMatrix(new List<int>(rowIds).ToArray(), offerList.ToArray(), slots, bots);
            x.Fill(bidOf, leases, offerIndex, now, declinedSince, options);
            return x;
        }

        /// <summary>Kind, then target, then sub-key: the column order (and the order of the grants).</summary>
        public static int KeyOrder(WorkKey a, WorkKey b)
        {
            int c = ((int)a.Kind).CompareTo((int)b.Kind);
            if (c == 0) { c = a.Target.CompareTo(b.Target); }
            return c != 0 ? c : a.Sub.CompareTo(b.Sub);
        }
    }
}
