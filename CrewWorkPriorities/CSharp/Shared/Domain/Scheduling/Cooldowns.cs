// contract 2.22.2 C0 (SPEC-2.22.2.md §2.5 "Failure memory"). Owner after fan-out: K4 (FailMemory reads it). Pure.
// 2.22.6 C0 (SPEC-2.22.6 §3.11, §4.1): the three medical back-offs (RescuePause, FetchFailed, TreatBackOff) with their old seconds,
// each an EndCause of its own so FailMemory (unchanged but for an optional seconds) holds them; K1 and K2 note them with
// <CareFixes rescueboard> on, the private tables stay for rescueboard=false.
// 2.22.7 C0 (SPEC-2.22.7 §3.7 W5): the wave-2 features' skip and fail dictionaries as causes with today's seconds (K2, K3, K4
// note them with <BoardFixes jobswave2> on); nothing notes them before the packages merge.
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
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.7 W5): nowhere to put it (Tidy's FailCooldown, FloorSweep's noPlace: 600 s as today).</summary>
        public const float NoPlace = 600f;
        /// <summary>2.22.7 (C0, §3.7): FloorSweep's prefab fails (600 s as today).</summary>
        public const float PrefabFails = 600f;
        /// <summary>2.22.7 (C0, §3.7): Extinguishers' TakenCooldown (10 s as today).</summary>
        public const float Taken = 10f;
        /// <summary>2.22.7 (C0, §3.7): Refuel's bad spares (60 s, its FailMax).</summary>
        public const float BadSpare = 60f;
        /// <summary>2.22.7 (C0, §3.7): Lending's and Sidearm's refusals (Sidearm's RetryDelay 300 s).</summary>
        public const float Refused = 300f;
        /// <summary>2.22.7 (C0, §3.7): Sidearm's AmmoRetry (120 s as today).</summary>
        public const float RetryAmmo = 120f;
        /// <summary>2.22.7 (C0, §3.7): TurretAmmo's RunCooldown (20 s as today).</summary>
        public const float TurretRun = 20f;
        /// <summary>2.22.7 (C0, §3.7): HuskCure's next craft (120 s).</summary>
        public const float CraftRetry = 120f;
        /// <summary>2.22.7 (C0, §3.9): a salvage site with a known able hostile (= Hysteresis.SalvageClear, 30 s).</summary>
        public const float SiteHostile = 30f;
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.3): after the door gate refused a Job write (the player's touch window is 10 s).</summary>
        public const float DoorRefused = 10f;
        /// <summary>2.22.8 (C0, §3.5): a door whose button is only on the other side for this bot.</summary>
        public const float ButtonOtherSide = 30f;
        /// <summary>2.22.8 (C0, §3.1): no reachable extinguisher (= the 2.22.7 Extinguishers retry).</summary>
        public const float NoExtinguisher = 30f;
        /// <summary>2.22.8 (C0, §3.9): the welding tool ran dry (time for the refill errand).</summary>
        public const float WeldDry = 60f;
        /// <summary>2.22.8 (C0, §3.8): one relay question per relay per 10 minutes (§9 power.relay).</summary>
        public const float RelayAsk = 600f;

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
            EndCause.NoPlace => NoPlace,
            EndCause.PrefabFails => PrefabFails,
            EndCause.Taken => Taken,
            EndCause.BadSpare => BadSpare,
            EndCause.Refused => Refused,
            EndCause.RetryAmmo => RetryAmmo,
            EndCause.TurretRun => TurretRun,
            EndCause.CraftRetry => CraftRetry,
            EndCause.SiteHostile => SiteHostile,
            EndCause.DoorRefused => DoorRefused,
            EndCause.ButtonOtherSide => ButtonOtherSide,
            EndCause.NoExtinguisher => NoExtinguisher,
            EndCause.WeldDry => WeldDry,
            EndCause.RelayAsk => RelayAsk,
            _ => 0f,
        };
    }
}
