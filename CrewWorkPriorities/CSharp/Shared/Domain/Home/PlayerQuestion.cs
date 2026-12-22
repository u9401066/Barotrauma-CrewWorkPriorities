// 2.23.0 K5 (SPEC-2.23.0 §5): one rule for "ask a player first", shared by the purchases and the surgery consent. Pure: BCL
// only, the time is a parameter.
namespace CrewWorkPriorities
{
    /// <summary>Where a question to a player stands (<see cref="PlayerQuestion.State"/>).</summary>
    internal enum QuestionState
    {
        /// <summary>Nothing asked.</summary>
        None = 0,
        /// <summary>Asked, no answer yet.</summary>
        Waiting,
        /// <summary>Agreed, and the answer still holds.</summary>
        Yes,
        /// <summary>Refused, and the refusal still holds.</summary>
        No,
        /// <summary>The question or its answer is too old: asked again.</summary>
        Expired,
        /// <summary>What was asked is no longer what would be done: asked again.</summary>
        Changed,
    }

    /// <summary>
    /// A question put to a player before something is done with his money or his body (2.23.0): an answer counts only for
    /// exactly what was asked (<see cref="Subject"/>) and only for a while. Silence is never a yes.
    /// </summary>
    internal sealed class PlayerQuestion
    {
        /// <summary>
        /// A yes sooner than this after the question isn't an answer to it (s): a repeated or late message, or one typed before
        /// the question was there to read.
        /// </summary>
        public const double ReadFor = 3.0;

        /// <summary>What was asked, as a signature ("" when nothing was).</summary>
        public string Subject { get; private set; } = "";
        /// <summary>When it was asked, and when it was answered (NaN: not).</summary>
        public double AskedAt { get; private set; } = double.NaN;
        /// <summary>When it was answered (NaN: not).</summary>
        public double AnsweredAt { get; private set; } = double.NaN;
        /// <summary>The answer was yes.</summary>
        private bool agreed;

        /// <summary>Asks about <paramref name="subject"/>: an earlier answer is gone.</summary>
        public void Ask(string subject, double now)
        {
            Subject = subject ?? "";
            AskedAt = now;
            AnsweredAt = double.NaN;
            agreed = false;
        }

        /// <summary>
        /// The player answers. True: the answer counts, because the question is still open, still about
        /// <paramref name="subject"/> (what would be done now) and, for a yes, was there to read (<see cref="ReadFor"/>).
        /// </summary>
        public bool Answer(bool yes, string subject, double now, double askFor)
        {
            if (State(subject, now, askFor, 0.0, 0.0) != QuestionState.Waiting) { return false; }
            if (yes && now - AskedAt < ReadFor) { return false; }
            agreed = yes;
            AnsweredAt = now;
            return true;
        }

        /// <summary>
        /// Where it stands about <paramref name="subject"/>: a question is open for <paramref name="askFor"/> seconds, a yes
        /// holds for <paramref name="yesFor"/>, a no for <paramref name="noFor"/>. A clock that went back counts as expired.
        /// </summary>
        public QuestionState State(string subject, double now, double askFor, double yesFor, double noFor)
        {
            if (double.IsNaN(AskedAt) || Subject.Length == 0) { return QuestionState.None; }
            if (Subject != (subject ?? "")) { return QuestionState.Changed; }
            double since = now - (double.IsNaN(AnsweredAt) ? AskedAt : AnsweredAt);
            double holds = double.IsNaN(AnsweredAt) ? askFor : agreed ? yesFor : noFor;
            if (since < 0.0 || since > holds) { return QuestionState.Expired; }
            return double.IsNaN(AnsweredAt) ? QuestionState.Waiting : agreed ? QuestionState.Yes : QuestionState.No;
        }

        /// <summary>Forgets the question and its answer (used up, withdrawn).</summary>
        public void Clear()
        {
            Subject = "";
            AskedAt = AnsweredAt = double.NaN;
            agreed = false;
        }
    }
}
