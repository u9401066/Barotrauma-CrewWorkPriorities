// 2.21.0 (WP1). Pure: BCL only, no game type, no clock. The clearing (IMPL.md 3.3, rev 2) on the matrix of ClearingMatrix.
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>The solve: the assignment, the churn cap, the grants with their reasons and runners-up, the journal's notes.</summary>
    internal static partial class ClearingHouse
    {
        /// <summary>Non-emergency transfers (a task moving from its holder to another bot) allowed per solve (I10).</summary>
        public const int ChurnCap = 2;

        /// <summary>
        /// Decides the grants for <paramref name="offers"/> from <paramref name="bids"/>, given the current
        /// <paramref name="leases"/> (a holder keeps its task unless another cell beats it plus its stick and its tenure is
        /// over, or an emergency). Players' rows are never granted. Without the decline times of the overload the floor
        /// drafts at once when every feasible bidder declined.
        /// </summary>
        public static ClearingPlan Solve(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, double now) => Solve(offers, members, bids, leases, now, null);

        /// <summary>
        /// The clearing (IMPL.md 3.3): the matrix (<see cref="ClearingMatrix.Build"/>), the assignment with the highest total
        /// (<see cref="Assign"/>), at most <see cref="ChurnCap"/> non-emergency transfers (the ones with the least gain are
        /// undone: their holder keeps the task), then one grant per bot that got a slot, in key order (a grant to the
        /// current holder is a keep; a holder left out is not a release, its lease ends by its own rules), and the notes:
        /// honoured declines, floors waiting, drafts, transfers held back, offers left open and why.
        /// <paramref name="declinedSince"/> is the caller's state between solves (since when every feasible bidder has
        /// declined each key), updated here; null: no times kept. A tether (the reactor warden) is held beside one exclusive
        /// task, so tether offers are cleared first and the other offers then, with the new tether holders tethered (no far
        /// work) and the churn cap shared: a warden is never moved off its tether just because it was matched to another task.
        /// </summary>
        public static ClearingPlan Solve(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, double now, IDictionary<WorkKey, double> declinedSince) =>
            Solve(offers, members, bids, leases, now, declinedSince, null);

        /// <summary>
        /// 2.22.2 (K2, §22 fix 2): the base solve with the holders' grace (<paramref name="graced"/>: keys whose holder's own
        /// cell went blocked inside its grace; null: none, the 2.21 solve exactly).
        /// </summary>
        public static ClearingPlan Solve(IReadOnlyList<WorkOffer> offers, IReadOnlyList<MemberRow> members, IReadOnlyList<BidRow> bids,
            IReadOnlyList<LeaseRow> leases, double now, IDictionary<WorkKey, double> declinedSince, ICollection<WorkKey> graced)
        {
            var options = graced == null ? MatrixOptions.Base : new MatrixOptions(ClearingMatrix.FloorBid, graced, null);
            var plan = new ClearingPlan();
            var tethers = new List<WorkOffer>();
            var others = new List<WorkOffer>();
            var live = new HashSet<WorkKey>();
            if (offers != null)
            {
                foreach (var o in offers)
                {
                    live.Add(o.Key);
                    (WorkKinds.HoldOf(o.Key.Kind) == LeaseHold.Tether ? tethers : others).Add(o);
                }
            }
            var leaseList = leases == null ? new List<LeaseRow>() : new List<LeaseRow>(leases);
            int churn = ChurnCap;
            if (tethers.Count > 0)
            {
                var t = ClearingMatrix.Build(tethers, members, bids, leaseList, now, declinedSince, options);
                int first = plan.Grants.Count;
                churn -= Clear(t, plan, churn);
                for (int i = first; i < plan.Grants.Count; i++)
                {
                    var g = plan.Grants[i];
                    int o = Array.FindIndex(t.Offers, w => w.Key.Equals(g.Key));
                    if (o < 0 || t.Holders[o].Contains(g.MemberId)) { continue; }
                    leaseList.Add(new LeaseRow(g.Key, g.MemberId, t.Offers[o].Class, LeaseHold.Tether, LeaseState.Travelling, now, now,
                        LeaseRules.WorthOf(t.Offers[o], Horizon)));
                }
            }
            Clear(ClearingMatrix.Build(others, members, bids, leaseList, now, declinedSince, options), plan, Math.Max(0, churn));
            DropStale(declinedSince, live);
            return plan;
        }

        /// <summary>Forgets the decline times of keys no longer on offer (the caller's state between solves).</summary>
        private static void DropStale(IDictionary<WorkKey, double> declinedSince, HashSet<WorkKey> live)
        {
            if (declinedSince == null) { return; }
            var stale = new List<WorkKey>();
            foreach (var k in declinedSince.Keys) { if (!live.Contains(k)) { stale.Add(k); } }
            foreach (var k in stale) { declinedSince.Remove(k); }
        }

        /// <summary>
        /// One clearing on a built matrix: the assignment, at most <paramref name="cap"/> non-emergency transfers (the ones with
        /// the least gain undone), the grants in key order and the notes; returns the transfers it made.
        /// </summary>
        private static int Clear(ClearingMatrix x, ClearingPlan plan, int cap)
        {
            int[] assign = Assign(x.Value);
            var held = new List<(int Row, int Offer)>();
            for (int pass = 0; pass <= x.Members.Length + x.Offers.Length; pass++)
            {
                var moves = Transfers(x, assign);
                if (moves.Count <= cap) { break; }
                moves.Sort((a, b) => b.Gain != a.Gain ? b.Gain.CompareTo(a.Gain) : a.Offer != b.Offer ? a.Offer.CompareTo(b.Offer) : a.Row.CompareTo(b.Row));
                for (int i = cap; i < moves.Count; i++)
                {
                    x.Pin(moves[i].Row, moves[i].Offer);
                    held.Add((moves[i].Row, moves[i].Offer));
                }
                assign = Assign(x.Value);
            }
            var granted = new bool[x.Offers.Length];
            var cols = new List<(int Col, int Row)>();
            for (int r = 0; r < assign.Length; r++)
            {
                if (assign[r] >= 0 && x.ColumnOffer[assign[r]] >= 0) { cols.Add((assign[r], r)); }
            }
            cols.Sort((a, b) => a.Col.CompareTo(b.Col));
            foreach (var (c, r) in cols)
            {
                int o = x.ColumnOffer[c];
                granted[o] = true;
                plan.Grants.Add(Grant(x, r, c, o));
            }
            Notes(x, plan, granted, held);
            return Transfers(x, assign).Count;
        }

        /// <summary>
        /// Holders losing their task this solve to another bot (or leaving it for another task) outside emergencies (neither
        /// the task nor the holder's new one is an emergency), with the gain of the move: what the holder and the takers
        /// get now minus what the holder's own cell was worth.
        /// </summary>
        private static List<(int Row, int Offer, float Gain)> Transfers(ClearingMatrix x, int[] assign)
        {
            var moves = new List<(int, int, float)>();
            for (int o = 0; o < x.Offers.Length; o++)
            {
                foreach (int h in x.Holders[o])
                {
                    int hr = x.RowOf(h);
                    if (hr < 0 || x.Why[hr, o] != ClearingMatrix.Block.None) { continue; }
                    float ownCell = x.Best(hr, o);
                    if (float.IsNegativeInfinity(ownCell)) { continue; }
                    int to = assign[hr] >= 0 ? x.ColumnOffer[assign[hr]] : -1;
                    if (to == o) { continue; }
                    float takers = 0f;
                    bool taken = false;
                    for (int r = 0; r < assign.Length; r++)
                    {
                        if (r == hr || assign[r] < 0 || x.ColumnOffer[assign[r]] != o) { continue; }
                        taken = true;
                        takers += x.Value[r, assign[r]];
                    }
                    if (to < 0 && !taken) { continue; }
                    if (LeaseRules.Emergency(x.Offers[o]) || (to >= 0 && LeaseRules.Emergency(x.Offers[to]))) { continue; }
                    float mine = assign[hr] >= 0 ? x.Value[hr, assign[hr]] : 0f;
                    moves.Add((hr, o, mine + takers - ownCell));
                }
            }
            return moves;
        }

        /// <summary>One grant: the bid behind it, drafted or not, the runner-up (the best other open bidder) and the reason in words.</summary>
        private static PlanGrant Grant(ClearingMatrix x, int r, int c, int o)
        {
            var offer = x.Offers[o];
            int member = x.Members[r], runnerUp = 0;
            float best = float.NegativeInfinity;
            for (int r2 = 0; r2 < x.Members.Length; r2++)
            {
                if (r2 == r || x.Why[r2, o] != ClearingMatrix.Block.None) { continue; }
                for (int c2 = 0; c2 < x.ColumnOffer.Length; c2++)
                {
                    if (x.ColumnOffer[c2] == o && !float.IsNaN(x.Raw[r2, c2]) && x.Raw[r2, c2] > best) { best = x.Raw[r2, c2]; runnerUp = x.Members[r2]; }
                }
            }
            bool drafted = x.Drafted[r, c];
            float bid = x.Raw[r, c];
            string reason;
            if (x.Holders[o].Contains(member)) { reason = "繼續做"; }
            else if (drafted && x.AllDeclined[o]) { reason = $"沒人肯去，指派 {member}"; }
            else if (drafted) { reason = $"不能推的工作（{NoDeclineWhy(offer)}），指派 {member}"; }
            else { reason = runnerUp != 0 ? $"出價最高 {Amount(bid)}（次高 {runnerUp}：{Amount(best)}）" : $"出價最高 {Amount(bid)}（只有他能做）"; }
            // 2.22.6.1 (H4 logging, outpost-2): a hand-over names why the old holder's own row didn't keep the task.
            int holder = 0;
            string holderWhy = null;
            foreach (int h in x.Holders[o])
            {
                if (h == member) { continue; }
                holder = h;
                int hr = x.RowOf(h);
                holderWhy = hr < 0 ? "不在這次的名冊" : HolderWords(x.Why[hr, o]);
                break;
            }
            return new PlanGrant(member, offer.Key, x.ColumnSlot[c], bid, drafted, runnerUp, reason, holder, holderWhy);
        }

        /// <summary>2.22.6.1: why a holder's own row lost its task, in words (its block in the matrix; None: it bid less).</summary>
        internal static string HolderWords(ClearingMatrix.Block why) => why switch
        {
            ClearingMatrix.Block.None => "出價比較低",
            ClearingMatrix.Block.NoBid => "沒出價（沒空、做不到或到不了）",
            ClearingMatrix.Block.Pinned => "別人自己的事",
            ClearingMatrix.Block.Declined => "拒絕了",
            ClearingMatrix.Block.Waiting => "大家都拒絕，等指派",
            ClearingMatrix.Block.Busy => "在做更值得的事",
            ClearingMatrix.Block.Tenure => "剛接的工作還在最短任期內",
            ClearingMatrix.Block.Tether => "被拴在崗位上，不能走遠",
            ClearingMatrix.Block.Reserve => "在待命",
            ClearingMatrix.Block.Held => "照舊拿著",
            _ => why.ToString(),
        };

        /// <summary>A bid in words: whole points, or two decimals below one (2.22.2: the Life and Ship layers' cells are lives).</summary>
        private static string Amount(float v) => Math.Abs(v) >= 1f ? v.ToString("0") : v.ToString("0.00");

        /// <summary>Why nobody may decline an offer, in words (2.21.1: a publisher's floor without a clock, 5a, is damage-control work).</summary>
        private static string NoDeclineWhy(in WorkOffer offer) =>
            offer.Class == WorkClass.Life ? "人命" : (offer.Needs & WorkNeeds.ForPlayer) != 0 ? "幫玩家" : offer.Critical ? "有時限" : offer.Floor ? "損管工作，不能推" : "有時限";

        /// <summary>The journal's notes of one solve (Traditional Chinese; member ids, the board names them).</summary>
        private static void Notes(ClearingMatrix x, ClearingPlan plan, bool[] granted, List<(int Row, int Offer)> held)
        {
            for (int o = 0; o < x.Offers.Length; o++)
            {
                var offer = x.Offers[o];
                string label = offer.Label.Length > 0 ? offer.Label : offer.Key.ToString();
                bool waiting = false, open = false;
                var blocks = new int[Enum.GetValues(typeof(ClearingMatrix.Block)).Length];
                for (int r = 0; r < x.Members.Length; r++)
                {
                    var why = x.Why[r, o];
                    blocks[(int)why]++;
                    if (why == ClearingMatrix.Block.None) { open = true; }
                    if (why == ClearingMatrix.Block.Waiting) { waiting = true; }
                    if (why == ClearingMatrix.Block.Declined) { plan.Notes.Add($"{x.Members[r]} 拒絕 {label}：{DeclineReason(x, r, o)}（還有別人能做）"); }
                }
                foreach (var g in plan.Grants)
                {
                    if (g.Drafted && g.Key.Equals(offer.Key)) { plan.Notes.Add($"{label}：{g.Reason}"); }
                }
                foreach (var (row, ho) in held)
                {
                    if (ho == o) { plan.Notes.Add($"{label}：本輪換手已達上限（{ChurnCap} 次），留給 {x.Members[row]}"); }
                }
                if (waiting)
                {
                    float wait = (offer.NoDecline ? ClearingMatrix.FloorCritical : ClearingMatrix.FloorOther) - x.DeclinedFor[o];
                    plan.Notes.Add($"{label}：大家都拒絕了，{Math.Max(0f, wait):0} 秒後指派");
                }
                if (granted[o] || x.Holders[o].Count > 0 || waiting) { continue; }
                plan.Notes.Add($"{label}：沒人做｜{OpenWhy(blocks, open, x.Members.Length)}");
            }
        }

        /// <summary>A decline's own words (the bid's reason) or a plain "不想去".</summary>
        private static string DeclineReason(ClearingMatrix x, int r, int o) =>
             x.Reasons.TryGetValue((x.Members[r], x.Offers[o].Key), out string why) && why.Length > 0 ? why : "不想去";

        /// <summary>Why an offer stays open, from how its cells were closed.</summary>
        private static string OpenWhy(int[] blocks, bool open, int rows)
        {
            if (open) { return "能做的人有更值得做的事（或太遠不划算）"; }
            if (rows == 0 || blocks[(int)ClearingMatrix.Block.NoBid] + blocks[(int)ClearingMatrix.Block.Pinned] == rows) { return "沒有人出價（沒空、做不到或到不了）"; }
            if (blocks[(int)ClearingMatrix.Block.Busy] > 0) { return "能做的人都在做更要緊的"; }
            if (blocks[(int)ClearingMatrix.Block.Tenure] > 0 || blocks[(int)ClearingMatrix.Block.Held] > 0) { return "剛換過手，先不動"; }
            if (blocks[(int)ClearingMatrix.Block.Tether] > 0) { return "能做的人被拴在別處，不能走遠"; }
            if (blocks[(int)ClearingMatrix.Block.Reserve] > 0) { return "能做的人在待命"; }
            return "大家都拒絕了";
        }
    }
}
