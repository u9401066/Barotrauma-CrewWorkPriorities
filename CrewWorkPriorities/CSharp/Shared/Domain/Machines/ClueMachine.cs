// contract 2.22.5 C0 (SPEC-2.22.5 §3.4, §4.1). Owner after fan-out: K4 (refinement of the table, reported in NOTES-K4). The
// enums are frozen (append only). Pure: BCL and this mod's Domain types only. C0 wrote the §3.4 table in full, so
// MachineCatalog is final at C0 and the checker passes.
namespace CrewWorkPriorities
{
    /// <summary>Where one clue is (2.22.5 §3.4, survey). Start: Unseen.</summary>
    internal enum ClueState : byte
    {
        /// <summary>記下: heard or smelled, nobody sent yet (Timed by &lt;IncidentFixes cluehorizon&gt;, then Expired).</summary>
        Unseen,
        /// <summary>已派查看: a survey job was granted (Timed by cluehorizon, then Expired; dwell 2 s).</summary>
        Offered,
        /// <summary>看過: someone looked (Awareness.Clues.Resolve); terminal.</summary>
        Seen,
        /// <summary>過期: nobody looked within the horizon; terminal (one Detail line).</summary>
        Expired,
    }

    /// <summary>What moves a clue.</summary>
    internal enum ClueEvent : byte
    {
        /// <summary>A survey job for it was granted.</summary>
        Offer,
        /// <summary>The job was withdrawn or failed.</summary>
        Withdraw,
        /// <summary>Someone looked (the investigate objective succeeded).</summary>
        Seen,
    }

    /// <summary>查看 (2.22.5 §3.4): the clue machine; the 120 s drop of Awareness.Clues becomes the Expired timeout.</summary>
    internal static class ClueMachine
    {
        /// <summary>The machine's name in the journal.</summary>
        public const string Name = "線索";

        /// <summary>The spec; <paramref name="horizon"/> is &lt;IncidentFixes cluehorizon&gt; (seconds a clue is kept unseen or offered).</summary>
        public static MachineSpec<ClueState, ClueEvent> Spec(float horizon) =>
            MachineSpec<ClueState, ClueEvent>.Define(Name, ClueState.Unseen)
                .State(ClueState.Unseen, "記下", horizon, ClueState.Expired)
                .State(ClueState.Offered, "已派查看", horizon, ClueState.Expired)
                .Dwell(ClueState.Offered, Hysteresis.ClueOfferedDwell)
                .Terminal(ClueState.Seen, "看過")
                .Terminal(ClueState.Expired, "過期")
                .On(ClueState.Unseen, ClueEvent.Offer, ClueState.Offered)
                .On(ClueState.Unseen, ClueEvent.Seen, ClueState.Seen)
                .On(ClueState.Offered, ClueEvent.Seen, ClueState.Seen)
                .On(ClueState.Offered, ClueEvent.Withdraw, ClueState.Unseen)
                // Rule 6: the pairs that change nothing, on purpose (§3.4).
                .Ignore(ClueState.Offered, ClueEvent.Offer, "已派")
                .Ignore(ClueState.Unseen, ClueEvent.Withdraw, "沒派")
                .Build();
    }
}
