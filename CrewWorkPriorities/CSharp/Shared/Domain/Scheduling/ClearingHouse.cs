// target: CrewWorkPriorities/CSharp/Shared/Domain/Scheduling/ClearingHouse.cs
// contract 2.21.0 (base commit). Owner after fan-out: WP1 core-domain. Pure: BCL only, no game type, no clock.
// IMPL.md 3.3 (rev 2): the neutral bid, the rectangular Hungarian assignment and the clearing (ClearingHouse.Solve.cs,
// on the matrix of ClearingMatrix.cs).
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>One bot's bid for one slot of one task: the neutral worth, its own personal term, or a stated decline.</summary>
    internal readonly struct BidRow
    {
        /// <summary>The bidder's entity id (never a player).</summary>
        public readonly int MemberId;
        /// <summary>The task.</summary>
        public readonly WorkKey Key;
        /// <summary>The slot (0 for every 2.21.0 kind but Treat's runner).</summary>
        public readonly int Slot;
        /// <summary>What the task is worth to a neutral bot at rest knowing what the crew knows, minus its time (points).</summary>
        public readonly float Neutral;
        /// <summary>The bidder's own term from its mind (points); exactly 0 at minds strength 0.</summary>
        public readonly float Personal;
        /// <summary>The bidder declined (with <see cref="Reason"/>); honoured only while someone else could take it and no clock runs.</summary>
        public readonly bool Declined;
        /// <summary>A volunteer (initiative on work nobody took).</summary>
        public readonly bool Volunteer;
        /// <summary>Why it declined or volunteered, in its own words (Traditional Chinese).</summary>
        public readonly string Reason;

        /// <summary>Builds a bid.</summary>
        public BidRow(int memberId, WorkKey key, float neutral, float personal = 0f, int slot = 0, bool declined = false, bool volunteer = false, string reason = "")
        {
            MemberId = memberId;
            Key = key;
            Slot = slot;
            Neutral = neutral;
            Personal = personal;
            Declined = declined;
            Volunteer = volunteer;
            Reason = reason ?? "";
        }

        /// <summary>The bid the clearing uses.</summary>
        public float Total => Neutral + Personal;
    }

    /// <summary>One grant the clearing decided, with its reason and the runner-up (for cwp_board why).</summary>
    internal readonly struct PlanGrant
    {
        /// <summary>Who gets it.</summary>
        public readonly int MemberId;
        /// <summary>The task.</summary>
        public readonly WorkKey Key;
        /// <summary>The slot.</summary>
        public readonly int Slot;
        /// <summary>The winning bid's total.</summary>
        public readonly float Bid;
        /// <summary>Taken by the floor without a bid (an announced draft for a life or a running ship clock).</summary>
        public readonly bool Drafted;
        /// <summary>The best other bidder's id (0: none).</summary>
        public readonly int RunnerUp;
        /// <summary>Why, in words.</summary>
        public readonly string Reason;
        /// <summary>2.22.6.1 (H4 logging): the task's holder this solve when it is someone else (0: none, or the winner holds it).</summary>
        public readonly int Holder;
        /// <summary>2.22.6.1 (H4 logging): why that holder's own row did not keep it, in words ("" when no other holder).</summary>
        public readonly string HolderWhy;

        /// <summary>Builds a grant.</summary>
        public PlanGrant(int memberId, WorkKey key, int slot, float bid, bool drafted, int runnerUp, string reason, int holder = 0, string holderWhy = null)
        {
            MemberId = memberId;
            Key = key;
            Slot = slot;
            Bid = bid;
            Drafted = drafted;
            RunnerUp = runnerUp;
            Reason = reason ?? "";
            Holder = holder;
            HolderWhy = holderWhy ?? "";
        }
    }

    /// <summary>What one clearing decided: grants, and notes for the journal (declines honoured, drafts, what stays open and why).</summary>
    internal sealed class ClearingPlan
    {
        /// <summary>The grants, in the order they were decided.</summary>
        public readonly List<PlanGrant> Grants = new List<PlanGrant>();
        /// <summary>Lines for the journal (Traditional Chinese).</summary>
        public readonly List<string> Notes = new List<string>();
        /// <summary>2.22.2 (K2): the layer each grant was decided in, parallel to <see cref="Grants"/> (empty from the base solve).</summary>
        public readonly List<Layer> Layers = new List<Layer>();
    }

    /// <summary>
    /// The clearing house on plain values: among the bids for the open tasks of board-solved kinds, the allocation with the
    /// highest total bid, one exclusive task per bot, a task's slots up to its hands, a holder's own task raised by its
    /// stick; then the floor (a Life task or a Ship task with a running clock that someone could do is never left because
    /// of declines: on a crew of three or fewer the least unwilling is drafted in the same tick). Deterministic: ties by id.
    /// </summary>
    internal static partial class ClearingHouse
    {
        /// <summary>The planning horizon in seconds (what waiting one more horizon would cost is a task's delay term).</summary>
        public const float Horizon = 20f;
        /// <summary>Points one second of a bot's time costs.</summary>
        public const float Kappa = 0.1f;
        /// <summary>The cost the assignment gives an infeasible cell (dominates any sum of real bids).</summary>
        private const double Infeasible = 1e12;

        /// <summary>
        /// The rectangular assignment that maximises the total of <paramref name="value"/>[row, column] (rows = bots, columns =
        /// slots plus one idle column per bot; float.NegativeInfinity = infeasible), O(rows² × columns): the Hungarian method
        /// with potentials on the smaller side (the matrix is transposed when it has more rows than columns). It first
        /// assigns as many rows as possible to feasible cells, then maximises their total; ties go to the lower column and
        /// row index, so the same matrix always gives the same answer. Returns the column of each row, -1 for none.
        /// </summary>
        public static int[] Assign(float[,] value)
        {
            int rows = value.GetLength(0), cols = value.GetLength(1);
            var result = new int[rows];
            for (int i = 0; i < rows; i++) { result[i] = -1; }
            if (rows == 0 || cols == 0) { return result; }
            bool transpose = rows > cols;
            int n = transpose ? cols : rows, m = transpose ? rows : cols;
            var cost = new double[n + 1, m + 1];
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    float v = transpose ? value[j - 1, i - 1] : value[i - 1, j - 1];
                    cost[i, j] = float.IsNaN(v) || float.IsInfinity(v) ? Infeasible : -(double)v;
                }
            }
            var match = Hungarian(cost, n, m);
            for (int j = 1; j <= m; j++)
            {
                int i = match[j];
                if (i == 0 || cost[i, j] >= Infeasible) { continue; }
                if (transpose) { result[j - 1] = i - 1; } else { result[i - 1] = j - 1; }
            }
            return result;
        }

        // Ref R9: derived code. This is the cp-algorithms "Hungarian algorithm" O(n^2 m) listing (potentials u/v, way, minv,
        // used), transcribed to C# with p renamed match; CC BY-SA 4.0, attribution in docs/REFERENCES.md.
        /// <summary>
        /// The minimum-cost assignment of every row 1..n to a distinct column 1..m (n ≤ m, 1-based, row and column 0 unused):
        /// the shortest augmenting path form with potentials. Returns, per column, its row (0: none).
        /// </summary>
        private static int[] Hungarian(double[,] cost, int n, int m)
        {
            var u = new double[n + 1];
            var v = new double[m + 1];
            var match = new int[m + 1];
            var way = new int[m + 1];
            var minv = new double[m + 1];
            var used = new bool[m + 1];
            for (int i = 1; i <= n; i++)
            {
                match[0] = i;
                int j0 = 0;
                for (int j = 0; j <= m; j++) { minv[j] = double.PositiveInfinity; used[j] = false; }
                do
                {
                    used[j0] = true;
                    int i0 = match[j0], j1 = 0;
                    double delta = double.PositiveInfinity;
                    for (int j = 1; j <= m; j++)
                    {
                        if (used[j]) { continue; }
                        double cur = cost[i0, j] - u[i0] - v[j];
                        if (cur < minv[j]) { minv[j] = cur; way[j] = j0; }
                        if (minv[j] < delta) { delta = minv[j]; j1 = j; }
                    }
                    for (int j = 0; j <= m; j++)
                    {
                        if (used[j]) { u[match[j]] += delta; v[j] -= delta; }
                        else { minv[j] -= delta; }
                    }
                    j0 = j1;
                }
                while (match[j0] != 0);
                do
                {
                    int j1 = way[j0];
                    match[j0] = match[j1];
                    j0 = j1;
                }
                while (j0 != 0);
            }
            return match;
        }

        /// <summary>
        /// The neutral bid of a bot that needs <paramref name="seconds"/> to get there: the task's value, plus its urgency
        /// (<see cref="Urgency"/>: what waiting one horizon from now costs against its clock), minus the bot's time
        /// (<see cref="Kappa"/> per second), minus what arriving after the clock loses (<see cref="Lateness"/>);
        /// -infinity for no way (infinite or NaN seconds) and for a hard task the bot can't reach before its clock.
        /// The urgency is the task's, not the bot's: a bot that arrives later never bids more for the same task.
        /// </summary>
        public static float NeutralBid(in WorkOffer offer, float seconds)
        {
            if (float.IsInfinity(seconds) || float.IsNaN(seconds)) { return float.NegativeInfinity; }
            float s = Math.Max(0f, seconds);
            if (offer.Hard && offer.HasClock && s > offer.Clock) { return float.NegativeInfinity; }
            return offer.Value + Urgency(offer) - Kappa * s - Lateness(offer, s);
        }

        /// <summary>
        /// What waiting one horizon from now costs a task against its clock: Value x clamp((Horizon - Clock) / Horizon, 0, 1)
        /// (0 without a clock, the full value once the clock is inside the horizon or past).
        /// </summary>
        public static float Urgency(in WorkOffer offer) =>
            offer.HasClock ? offer.Value * Clamp01((Horizon - offer.Clock) / Horizon) : 0f;

        /// <summary>
        /// What arriving <paramref name="seconds"/> from now loses against the clock: Value x clamp((seconds - Clock) / Horizon,
        /// 0, 1) (0 in time or without a clock, the full value a horizon late).
        /// </summary>
        public static float Lateness(in WorkOffer offer, float seconds) =>
            offer.HasClock ? offer.Value * Clamp01((seconds - offer.Clock) / Horizon) : 0f;

        /// <summary>Keeps a share within 0..1 (NaN: 0).</summary>
        private static float Clamp01(float x) => float.IsNaN(x) ? 0f : Math.Max(0f, Math.Min(1f, x));
    }
}
