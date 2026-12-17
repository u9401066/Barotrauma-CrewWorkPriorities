// contract 2.22.2 C0 (SPEC-2.22.2-ADDENDUM §4.3), written by K2 (every approximate term marked // APPROX:).
// Pure. CWP102 (tools/inspect/Analyzers.cs): no float literal here other than 0, 1, 0.5: the numbers are in Weights.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The value of one cell of the board's matrix (2.22.2 §4.3): bot × offer, in lives or points by layer.</summary>
    internal static class Value
    {
        /// <summary>Block word: no way there (infinite or unknown seconds).</summary>
        public const string NoWay = "到不了";
        /// <summary>Block word: a hard task the bot can't reach before its clock.</summary>
        public const string TooLate = "來不及";
        /// <summary>Block word: the target is already lost and the cell carries a risk.</summary>
        public const string Lost = "已經救不回來，不冒險";

        /// <summary>The cell of a target that is not lost (<see cref="Cell(in WorkOffer, in Stake, in Appraisal, Weights, float, float, bool)"/>).</summary>
        public static CellTerms Cell(in WorkOffer offer, in Stake stake, in Appraisal appraisal, Weights w, float personal, float stick) =>
            Cell(offer, stake, appraisal, w, personal, stick, lost: false);

        /// <summary>
        /// §4.3: P now and H later, Life/Ship cell = S·q·(P(τ) − P(τ+H)) − R − O − C − κ_L·τ (lives), Rest cell = points +
        /// PointsPerLife·(Prevented − R − O − C) − κ·τ + personal (points; the personal term only here). Blocked: the
        /// appraisal's own block, no way, a hard task too late (as the base's neutral bid), a lost target with a risk, a risk
        /// over its class's cap (<see cref="Risk.WithinCap"/>). <see cref="CellTerms.Total"/> leaves out the stick: the
        /// matrix adds stick × |total| for the holder as on the base; <paramref name="stick"/> is only recorded.
        /// </summary>
        public static CellTerms Cell(in WorkOffer offer, in Stake stake, in Appraisal appraisal, Weights w, float personal, float stick, bool lost) =>
            Cell(offer, stake, appraisal, w, personal, stick, lost, float.NaN);

        /// <summary>
        /// The cell with the offer's shared "later" baseline (2.22.2 review fix): <paramref name="laterFrom"/> is the arrival
        /// the "H later" chance is measured from, the offer's best feasible arrival (<see cref="ClearingHouse.CellsOf"/>); NaN:
        /// the bot's own arrival. With the bot's own arrival a far bot whose own later arrival misses the knee showed a gain
        /// while the bot already on site showed none, and an emergency moved to the far bot. With one baseline per offer the
        /// cells of one column differ only by P(τ) and the costs: the nearer bot never scores lower for being near.
        /// </summary>
        public static CellTerms Cell(in WorkOffer offer, in Stake stake, in Appraisal appraisal, Weights w, float personal, float stick, bool lost, float laterFrom)
        {
            w ??= Weights.Default;
            var t = new CellTerms
            {
                Layer = stake.Layer,
                Risk = appraisal.Risk,
                Parts = appraisal.Parts,
                Opp = appraisal.Opportunity,
                Res = appraisal.Resources,
                Stick = stick,
                Points = stake.PointsFromOffer ? offer.Value : stake.Points,
                Block = appraisal.Block,
                Total = float.NegativeInfinity,
            };
            float tau = appraisal.Seconds;
            if (t.Block != null) { return t; }
            if (float.IsNaN(tau) || float.IsInfinity(tau)) { t.Block = NoWay; return t; }
            tau = Math.Max(0f, tau);
            if (offer.Hard && offer.HasClock && tau > offer.Clock) { t.Block = TooLate; return t; }
            float d = stake.WorkSeconds;
            t.PNow = Success(offer, tau, d, w);
            // APPROX A1: "H later" from the offer's best arrival (laterFrom), the counterfactual "nobody goes now, the best goes later".
            t.PLater = Later(offer, float.IsNaN(laterFrom) ? tau : Math.Max(0f, laterFrom), d, w.LaterBy(stake.Layer), w);
            float savable = stake.Lives * stake.Q * t.PNow;
            // §4.4: nothing is risked for what is already lost.
            if (lost && appraisal.Risk > 0f) { t.Block = Lost; return t; }
            if (!Risk.WithinCap(offer.Class, appraisal.Risk, savable, w, out string why)) { t.Block = why; return t; }
            float subtract = appraisal.Risk + appraisal.Opportunity + appraisal.Resources;
            if (stake.Layer == Layer.Rest)
            {
                t.Time = w.Kappa * tau;
                t.Personal = personal;
                t.Total = t.Points + w.PointsPerLife * (stake.Prevented - subtract) - t.Time + personal;
                return t;
            }
            // APPROX A1: "now against H later" as the marginal value of going now (can be below 0 for a bot slower than best + H).
            t.Gain = stake.Lives * stake.Q * (t.PNow - t.PLater);
            // APPROX: κ_L, a small price of time in lives, only breaks ties between equal gains.
            t.Time = w.TimeLives * tau;
            t.Total = t.Gain - subtract - t.Time;
            return t;
        }

        /// <summary>
        /// P_t(τ): the chance the work succeeds when its effect starts in <paramref name="tau"/> seconds and takes
        /// <paramref name="d"/>: 1 without a clock; 1 while τ + d ≤ (1 − m)·T, linear down to PastClockChance at τ + d = T,
        /// PastClockChance from there and once the clock is past (the target not lost; APPROX A1). 2.22.2 review fix: P fell
        /// to 0 at τ + d ≥ T and jumped back to PastClockChance at T ≤ 0, so a life nobody could reach in time dropped to the
        /// Rest layer (property cap, no dead letter) until its clock ran out; now P is continuous and never rises with time.
        /// </summary>
        public static float Success(in WorkOffer offer, float tau, float d, Weights w)
        {
            if (!offer.HasClock) { return 1f; }
            float clock = offer.Clock;
            if (clock <= 0f) { return w.PastClockChance; }
            float end = tau + d, full = (1f - w.ClockMargin) * clock;
            if (end <= full) { return 1f; }
            if (end >= clock) { return w.PastClockChance; }
            return w.PastClockChance + (1f - w.PastClockChance) * (clock - end) / (clock - full);
        }

        /// <summary>
        /// P_t(τ + H), "nobody goes now, the best goes later": 1 while τ + H + d ≤ (1 − m)·T, linear down to 0 at T, 0 from
        /// there and past the clock: the chance left late (PastClockChance) is lost by waiting (APPROX A1: §4.3's "P ≡
        /// PastClockChance" read as "now or never", so a late or overdue life keeps a gain and stays in its layer).
        /// </summary>
        public static float Later(in WorkOffer offer, float tau, float d, float laterBy, Weights w)
        {
            if (!offer.HasClock) { return 1f; }
            float clock = offer.Clock;
            if (clock <= 0f) { return 0f; }
            float end = tau + laterBy + d, full = (1f - w.ClockMargin) * clock;
            if (end <= full) { return 1f; }
            if (end >= clock) { return 0f; }
            return (clock - end) / (clock - full);
        }

        /// <summary>
        /// Seconds from now until P(τ + H) starts to fall (the offer's "knee", §7.2 b): (1 − m)·(T − x) = τ + H + d. Negative:
        /// already falling. +infinity without a running clock.
        /// </summary>
        public static float Knee(in WorkOffer offer, float tau, float d, float laterBy, Weights w)
        {
            if (!offer.HasClock || offer.Clock <= 0f) { return float.PositiveInfinity; }
            return offer.Clock - (tau + laterBy + d) / (1f - w.ClockMargin);
        }

        /// <summary>Seconds from now until P(τ) reaches 0 (nothing changes with time after it). +infinity without a running clock.</summary>
        public static float Gone(in WorkOffer offer, float tau, float d) =>
            !offer.HasClock || offer.Clock <= 0f ? float.PositiveInfinity : offer.Clock - (tau + d);
    }
}
