// contract 2.22.2 C0 (SPEC-2.22.2.md §2.5 "Failure memory"). Owner after fan-out: K4 (FailMemory reads it). Pure.
namespace CrewWorkPriorities
{
    /// <summary>
    /// How long the same bot is kept off the same task after a lease ended, by cause (SPEC-2.22.2 §2.5). One table that
    /// replaces, over 2.22.2–2.22.6, the features' own back-offs; 2.22.2 uses it only for actuated kinds (FailMemory).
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

        /// <summary>Seconds the bot stays off the task after a lease ended with <paramref name="cause"/> (0: none).</summary>
        public static float Of(EndCause cause) => cause switch
        {
            EndCause.Unreachable => Unreachable,
            EndCause.Stalled => Stalled,
            EndCause.NoShow => NoShow,
            EndCause.Failed => Failed,
            _ => 0f,
        };
    }
}
