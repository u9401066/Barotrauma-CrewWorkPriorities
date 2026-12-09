// target: CrewWorkPriorities/CSharp/Shared/Domain/Mind/MindRules.cs
// 2.21.0 minds (WP7, contract filled). Pure: BCL only, no game type, no clock.
// Few, Effective and Scale are the design's formulas. Term and Shift are here; Consider in MindRules.Acts.cs; Appraise and
// Decay in MindRules.State.cs. Every rule returns the neutral answer at strength 0, exactly.
using System;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The minds' rules on plain values: how strongly personality acts on this crew, the bounded personal term a bot adds
    /// to a kind's neutral cost, the thresholds it shifts, whether it accepts, declines (closed reasons, only with an
    /// alternative and never on a running clock), volunteers or asks, and how events move its state.
    /// </summary>
    internal static partial class MindRules
    {
        /// <summary>The largest personal term in seconds of cost (gunnery draft, helper cost, the warden's walk).</summary>
        public const float SecondsCap = 30f;
        /// <summary>The largest personal term in board points.</summary>
        public const float PointsCap = 100f;
        /// <summary>The term never exceeds this share of the neutral value (times the strength).</summary>
        public const float TermShare = 0.5f;

        /// <summary>Few(n) = clamp((n - 1) / 5, 0.4, 1) for n fit, unordered managed bots: 0.4 with three bots (DESIGN Q.4).</summary>
        public static float Few(int bots) => Math.Max(0.4f, Math.Min(1f, (bots - 1) / 5f));

        /// <summary>The strength that acts: the &lt;Minds strength&gt; setting times Few(n), 0 when the setting is 0.</summary>
        public static float Effective(float setting, int bots) => setting <= 0f ? 0f : Math.Max(0f, Math.Min(1f, setting)) * Few(bots);

        /// <summary>A multiplier m applied at strength s: 1 + s (m - 1); exactly 1 at s = 0.</summary>
        public static float Scale(float m, float s) => s <= 0f ? 1f : 1f + s * (m - 1f);

        /// <summary>
        /// The personal term (in the kind's own unit: seconds of cost for Gun, Watch, Helm, Fuel, Carry, Standby; points
        /// for board bids) a bot with <paramref name="v"/> and <paramref name="state"/> adds to a task whose neutral cost is
        /// <paramref name="neutral"/>. Always finite; 0 at s = 0, and 0 for any task with a running clock on Life or Ship work
        /// (no trait scales a life or the ship). Positive means less willing (more cost); see <see cref="TermWith"/>.
        /// </summary>
        public static float Term(WorkKind kind, WorkClass cls, bool clockRunning, in TraitVector v, MindState state, float s, float neutral) =>
            TermWith(kind, cls, clockRunning, v, state, s, neutral, MindContext.None);

        /// <summary>
        /// <see cref="Term"/> with what the application knows about the task (danger at the site, trust toward the one helped,
        /// the seed for the whim, the unit's cap). Positive = less willing, in the unit of <paramref name="neutral"/>: the
        /// caller turns it into a bid (points) by negating it. Bounded by s × 0.5 × |neutral| and by 30 s / 100 points.
        /// </summary>
        public static float TermWith(WorkKind kind, WorkClass cls, bool clockRunning, in TraitVector v, MindState state, float s, float neutral, in MindContext ctx)
        {
            if (s <= 0f || state == null || float.IsNaN(neutral) || float.IsInfinity(neutral)) { return 0f; }
            if (clockRunning && (cls == WorkClass.Life || cls == WorkClass.Ship)) { return 0f; }
            if (kind == WorkKind.Treat && cls == WorkClass.Life) { return 0f; }
            float r = Reluctance(kind, v, state, s, ctx);
            if (r == 0f) { return 0f; }
            if (v.Whim > 0f) { r += v.Whim * Noise(ctx.Seed, ctx.KeyHash, ctx.Now); }
            float magnitude = Math.Abs(neutral);
            float bound = Math.Min(s * TermShare * magnitude, ctx.Points ? PointsCap : SecondsCap);
            float term = Math.Max(-bound, Math.Min(bound, s * r * magnitude));
            return float.IsNaN(term) || float.IsInfinity(term) ? 0f : term;
        }

        /// <summary>
        /// How unwilling a bot is at full strength, as a share of the neutral value (negative: keen). Kinds without a
        /// personal term (pinned own needs, 2.20 claims) give 0.
        /// </summary>
        private static float Reluctance(WorkKind kind, in TraitVector v, MindState state, float s, in MindContext ctx)
        {
            float morale = MoraleFactor(state);
            float aversion = Aversion(state, s, ctx.StateScale);
            float danger = ctx.Danger ? v.Risk * aversion - 1f : 0f;
            float tired = Math.Max(0f, state.Fatigue - 50f) / 50f / Math.Max(0.5f, v.Stamina);
            float confidence = ConfidenceOf(state, kind) - 1f;
            switch (kind)
            {
                case WorkKind.Gun:
                case WorkKind.Watch:
                case WorkKind.Helm:
                case WorkKind.Standby:
                    // Initiative and sense of duty lower the draft; danger raises it for the risk-averse (tough lowers it).
                    return -0.5f * (v.Initiative * morale - 1f) - 0.5f * (v.Duty - 1f) + 0.5f * danger + 0.3f * tired - 0.5f * confidence;
                case WorkKind.Fuel:
                    // An indoor duty near one machine: the dutiful and the careful want it, the reckless don't.
                    return -0.5f * (v.Duty - 1f) - 0.25f * (v.Risk - 1f) - 0.2f * (v.Stubborn - 1f) + 0.3f * tired - 0.5f * confidence;
                case WorkKind.Carry:
                case WorkKind.Help:
                    return -0.5f * (Helpful(v, state, ctx.Trust) - 1f) + 0.5f * danger;
                case WorkKind.Cover:
                    // A cover always goes where a hostile is.
                    return 0.5f * (v.Risk * aversion - 1f) - 0.3f * (Helpful(v, state, ctx.Trust) - 1f);
                case WorkKind.Treat:
                    return -0.25f * (v.Diligence - 1f) - 0.25f * (v.Social * morale - 1f) + 0.5f * danger;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// A threshold shifted by personality and state, within the dial's bounds (e.g. SeekCareAt 30 → 24..38 at s = 1).
        /// Exactly <paramref name="neutral"/> at s = 0.
        /// </summary>
        public static float Shift(MindDial dial, in TraitVector v, MindState state, float s, float neutral)
        {
            if (s <= 0f || float.IsNaN(neutral) || float.IsInfinity(neutral)) { return neutral; }
            float fatigue = state == null ? 0f : state.Fatigue;
            float m;
            float lo = 0.5f, hi = 2f;
            switch (dial)
            {
                case MindDial.SeekCareAt:
                case MindDial.SelfCareAt:
                    // The fearful go to the caregiver earlier, the tough later (Casualty's off-duty rule is untouched).
                    m = 1f + s * (v.Risk - 1f) * 0.33f;
                    lo = 0.8f;
                    hi = 1.27f;
                    break;
                case MindDial.SuitHold:
                    m = 1f + s * (v.Vigilance - 1f);
                    break;
                case MindDial.StowDelay:
                    m = 1f + s * (1f - v.Diligence);
                    break;
                case MindDial.WatchShift:
                    m = (1f + s * (v.Duty - 1f)) * (1f - s * 0.3f * fatigue / 100f / Math.Max(0.5f, v.Stamina));
                    break;
                case MindDial.StandbyKeep:
                    m = Scale(v.Duty, s);
                    break;
                case MindDial.ChoreAge:
                    m = Scale(v.Diligence, s);
                    break;
                default:
                    return neutral;
            }
            float shifted = neutral * Math.Max(lo, Math.Min(hi, m));
            return float.IsNaN(shifted) || float.IsInfinity(shifted) ? neutral : shifted;
        }

        /// <summary>Stress above 50 raises risk aversion, at most ×1.5 (DESIGN P.3).</summary>
        public static float Aversion(MindState state) => state == null ? 1f : 1f + 0.5f * Math.Max(0f, Math.Min(100f, state.Stress) - 50f) / 50f;

        /// <summary>
        /// 2.21.1 (3a): the aversion at strength <paramref name="s"/>: 1 + k · 0.5 · (stress − 50) / 50 when
        /// <paramref name="scaled"/> (k = <see cref="StateK"/>: a neutral bot on three bots never reaches the danger line),
        /// else <see cref="Aversion(MindState)"/>.
        /// </summary>
        public static float Aversion(MindState state, float s, bool scaled) =>
            !scaled || state == null ? Aversion(state) : 1f + StateK(s) * 0.5f * Math.Max(0f, Math.Min(100f, state.Stress) - 50f) / 50f;

        /// <summary>Morale scales initiative and helpfulness 0.8..1.2 (1 at the resting 60).</summary>
        public static float MoraleFactor(MindState state) => state == null ? 1f : Math.Max(0.8f, Math.Min(1.2f, 1f + 0.2f * (state.Morale - 60f) / 40f));

        /// <summary>Helpfulness toward one crewmate: social × (1 + 0.3 trust) × morale.</summary>
        public static float Helpful(in TraitVector v, MindState state, float trust) => v.Social * (1f + 0.3f * trust) * MoraleFactor(state);

        /// <summary>Its own estimate of success at a kind, 0.8..1.1 (1 when nothing happened yet).</summary>
        public static float ConfidenceOf(MindState state, WorkKind kind) =>
            state != null && state.Confidence.TryGetValue(kind, out float c) ? Math.Max(0.8f, Math.Min(1.1f, c)) : 1f;

        /// <summary>Seeded noise in [-1, 1] for one task and one 10-second bucket (so a round replays).</summary>
        public static float Noise(int seed, int keyHash, double now)
        {
            unchecked
            {
                uint x = (uint)seed * 2654435761u ^ (uint)keyHash * 40503u ^ (uint)(long)Math.Floor(now / 10.0) * 2246822519u;
                x ^= x >> 15;
                x *= 2246822519u;
                x ^= x >> 13;
                x *= 3266489917u;
                x ^= x >> 16;
                return (x & 0xFFFFFF) * (2f / 0xFFFFFF) - 1f;
            }
        }
    }
}
