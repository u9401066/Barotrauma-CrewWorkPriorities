// contract 2.22.2 C0 (SPEC-2.22.2.md §2.5 "Failure memory"). Owner after fan-out: K4 (FailMemory reads it). Pure.
// 2.22.6 C0 (SPEC-2.22.6 §3.11, §4.1): the three medical back-offs (RescuePause, FetchFailed, TreatBackOff) with their old seconds,
// each an EndCause of its own so FailMemory (unchanged but for an optional seconds) holds them; K1 and K2 note them with
// <CareFixes rescueboard> on, the private tables stay for rescueboard=false.
namespace CrewWorkPriorities
{
    /// <summary>
    /// How long the same bot is kept off the same task after a lease ended, by cause (SPEC-2.22.2 §2.5). One table that
    /// replaces the features' own back-offs: 2.22.2 the actuated kinds' (FailMemory); 2.22.6 the medical back-offs moved here
    /// behind &lt;CareFixes rescueboard&gt; (RescuePause, FetchFailed, TreatBackOff, each on its own sub-key).
    /// </summary>
    internal static class Cooldowns
    {
        /// <summary>Vanilla gave up because the bot's path is unreachable (= TaskSpawner.Leaks).</summary>
        public const float Unreachable = 180f;
        /// <summary>No progress on site (= the 2.21.3 hand-over rule).</summary>
        public const float Stalled = 30f;
        /// <summary>Never set out.</summary>
        public const float NoShow = 30f;
        /// <summary>Vanilla gave up for another reason.</summary>
        public const float Failed = 60f;
        /// <summary>The risk abort of 2.22.2 §4.7 (Revoked with a risk reason).</summary>
        public const float TooDangerous = 30f;
        /// <summary>
        /// 2.22.6 (C0, SPEC-2.22.6 §3.11): RescueGate's pause after giving up on a downed patient with nothing usable (its
        /// &lt;RescueGate wait&gt; default; K2 passes the setting's value when it differs, FailMemory.Note's seconds).
        /// </summary>
        public const float RescuePause = 60f;
        /// <summary>2.22.6 (C0, §3.11): Resuscitation's failed fetch (its FetchFailedFor, Resuscitation.Cpr.cs).</summary>
        public const float FetchFailed = 60f;
        /// <summary>2.22.6 (C0, §3.11): the Treat back-off (Patients.BackOff, Patients.Treat.cs).</summary>
        public const float TreatBackOff = 20f;

        /// <summary>Seconds the bot stays off the task after a lease ended with <paramref name="cause"/> (0: none).</summary>
        public static float Of(EndCause cause) => cause switch
        {
            EndCause.Unreachable => Unreachable,
            EndCause.Stalled => Stalled,
            EndCause.NoShow => NoShow,
            EndCause.Failed => Failed,
            EndCause.RescuePause => RescuePause,
            EndCause.FetchFailed => FetchFailed,
            EndCause.TreatBackOff => TreatBackOff,
            _ => 0f,
        };
    }
}
