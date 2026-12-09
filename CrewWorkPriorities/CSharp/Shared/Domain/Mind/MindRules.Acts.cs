// 2.21.0 minds (WP7): the acts. Pure: BCL only, no game type, no clock.
using System;

namespace CrewWorkPriorities
{
    /// <summary>The minds' acts: accept, take it grumbling, decline with a closed reason, volunteer, ask for cover.</summary>
    internal static partial class MindRules
    {
        /// <summary>How long a decline holds (seconds): the bot isn't asked again meanwhile and Roster.Alternatives leaves it out.</summary>
        public const double DeclineHold = 120.0;
        /// <summary>A task open this long without a taker may get a volunteer (seconds).</summary>
        public const float VolunteerAfter = 30f;
        /// <summary>Scaled risk × stress aversion at which danger at the site is a reason to decline.</summary>
        public const float DangerLine = 1.25f;
        /// <summary>Scaled risk × stress aversion at which a bot asks for cover before going into a room with a hostile.</summary>
        public const float CoverLine = 1.1f;
        /// <summary>Stress at which a bot is shaken (declines what isn't critical).</summary>
        public const float ShakenAt = 85f;
        /// <summary>Fatigue at which a bot is exhausted.</summary>
        public const float ExhaustedAt = 80f;

        /// <summary>
        /// Whether a bot takes a task: on a running clock (Life, Ship with a clock) never a decline (Accept or Reluctant); a
        /// decline needs <paramref name="alternatives"/> &gt; 0 and a reason from the closed list; chores are never declined.
        /// <paramref name="danger"/>: a known hostile or hazard at the site for this bot.
        /// </summary>
        public static MindVerdict Consider(in WorkOffer offer, in TraitVector v, MindState state, float s, int alternatives, bool danger, double now) =>
            ConsiderWith(offer, v, state, s, alternatives, now, new MindContext(danger, false, false, 0f, 0f, true, state?.Seed ?? 0, offer.Key.GetHashCode(), false, now));

        /// <summary>
        /// <see cref="Consider"/> with what the application read from the round (<see cref="MindContext"/>). A decline that
        /// still holds (<see cref="MindState.DeclinedUntil"/>) keeps its reason until it expires, but the floors are checked
        /// again every time: a clock that starts, a player who becomes the one helped or the last alternative gone turn it
        /// into Reluctant at once. Pure: the caller records a decline.
        /// </summary>
        public static MindVerdict ConsiderWith(in WorkOffer offer, in TraitVector v, MindState state, float s, int alternatives, double now, in MindContext ctx)
        {
            if (s <= 0f || state == null || offer.PinnedTo != 0) { return MindVerdict.Neutral; }
            var kind = offer.Key.Kind;
            bool helps = kind == WorkKind.Treat || kind == WorkKind.Carry || kind == WorkKind.Help;
            var reason = state.HasDeclined(offer.Key, now) && state.DeclinedWhy.TryGetValue(offer.Key, out var kept) ? kept : ReasonFor(offer, v, state, s, ctx);
            if (reason != DeclineReason.None)
            {
                if (MayDecline(offer, alternatives, ctx.Refuse) && IsPersonal(reason))
                {
                    return new MindVerdict(MindAct.Decline, reason, "mind.decline." + Word(reason));
                }
                // Overruled by a floor (a clock, a player, nobody else): it goes, saying what it thinks of it.
                return helps && ctx.Danger
                    ? new MindVerdict(MindAct.AskCover, reason, "mind.askcover")
                    : new MindVerdict(MindAct.Reluctant, reason, "mind.reluctant");
            }
            if (helps && ctx.Danger && Scale(v.Risk, s) * Aversion(state, s, ctx.StateScale) >= CoverLine)
            {
                return new MindVerdict(MindAct.AskCover, DeclineReason.Danger, "mind.askcover");
            }
            // Initiative above neutral (crazy, rude, joker, tough), not dampened below it by a low morale.
            if (ctx.OpenSeconds >= VolunteerAfter && offer.Class != WorkClass.Chore && v.Initiative > 1f && Scale(v.Initiative, s) * MoraleFactor(state) > 1f)
            {
                return new MindVerdict(MindAct.Volunteer, DeclineReason.None, "mind.volunteer");
            }
            return MindVerdict.Neutral;
        }

        /// <summary>
        /// A decline may be honoured: refusals on, not <see cref="WorkOffer.NoDecline"/> (a running Life/Ship clock or a player
        /// helped), not a chore (later, never no), and someone else could take it.
        /// </summary>
        public static bool MayDecline(in WorkOffer offer, int alternatives, bool refuse) =>
            refuse && !offer.NoDecline && offer.Class != WorkClass.Chore && offer.PinnedTo == 0 && alternatives > 0;

        /// <summary>The closed list of personal reasons (Unfit and Rule are rules, never a mind's decline).</summary>
        public static bool IsPersonal(DeclineReason reason) =>
            reason == DeclineReason.Danger || reason == DeclineReason.Exhausted || reason == DeclineReason.Shaken ||
            reason == DeclineReason.Distrust || reason == DeclineReason.NotMyTrade;

        /// <summary>The first reason this bot has against the task now (None: none); the state's lines scaled with <paramref name="s"/> when <see cref="MindContext.StateScale"/>.</summary>
        private static DeclineReason ReasonFor(in WorkOffer offer, in TraitVector v, MindState state, float s, in MindContext ctx)
        {
            if (ctx.Danger && Scale(v.Risk, s) * Aversion(state, s, ctx.StateScale) >= DangerLine) { return DeclineReason.Danger; }
            if (state.Stress >= ShakenLine(s, ctx.StateScale)) { return DeclineReason.Shaken; }
            if (state.Fatigue >= ExhaustedLine(s, ctx.StateScale)) { return DeclineReason.Exhausted; }
            if (ctx.Distrust) { return DeclineReason.Distrust; }
            if (ctx.OffTrade) { return DeclineReason.NotMyTrade; }
            return DeclineReason.None;
        }

        /// <summary>
        /// 2.21.1 (3a): how much the state's thresholds act at strength <paramref name="s"/> (the effective one, setting ×
        /// Few(n)): k = min(1, s / 0.5), so 1 from the default strength on six or more bots (nothing changes) and 0.4 on three.
        /// </summary>
        public static float StateK(float s) => Math.Max(0f, Math.Min(1f, s / 0.5f));

        /// <summary>The stress at which a bot is shaken: 100 − 15k when scaled (<see cref="StateK"/>), else <see cref="ShakenAt"/>.</summary>
        public static float ShakenLine(float s, bool scaled) => scaled ? 100f - 15f * StateK(s) : ShakenAt;

        /// <summary>The fatigue at which a bot is exhausted: 100 − 20k when scaled, else <see cref="ExhaustedAt"/>.</summary>
        public static float ExhaustedLine(float s, bool scaled) => scaled ? 100f - 20f * StateK(s) : ExhaustedAt;

        /// <summary>The reason's word in the line catalog ("danger", "nottrade"…).</summary>
        public static string Word(DeclineReason reason) => reason switch
        {
            DeclineReason.Danger => "danger",
            DeclineReason.Exhausted => "exhausted",
            DeclineReason.Shaken => "shaken",
            DeclineReason.Distrust => "distrust",
            DeclineReason.NotMyTrade => "nottrade",
            DeclineReason.Unfit => "unfit",
            DeclineReason.Rule => "rule",
            _ => "none",
        };

        /// <summary>The reason in the journal's words (Traditional Chinese).</summary>
        public static string Words(DeclineReason reason) => reason switch
        {
            DeclineReason.Danger => "那裡有敵人",
            DeclineReason.Exhausted => "太累了",
            DeclineReason.Shaken => "嚇壞了",
            DeclineReason.Distrust => "那裡有不信任的人拿著槍",
            DeclineReason.NotMyTrade => "不是本行，有更合適的人",
            DeclineReason.Unfit => "受傷或不適合值勤",
            DeclineReason.Rule => "規則不允許",
            _ => "",
        };

        /// <summary>The variant (1 or 2) a line takes for this mind and occasion: seeded, so a round replays.</summary>
        public static int Variant(int seed, int occasion) => 1 + (int)((uint)unchecked(seed * 31 + occasion) % 2u);

        /// <summary>The longest line a mind says (chat length); anything longer is cut.</summary>
        public const int MaxLine = 200;

        /// <summary>A line cut to <see cref="MaxLine"/> characters.</summary>
        public static string Cut(string line) => line == null ? "" : line.Length <= MaxLine ? line : line.Substring(0, Math.Max(0, MaxLine - 1)) + "…";
    }
}
