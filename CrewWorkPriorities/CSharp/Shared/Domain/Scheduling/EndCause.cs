// contract 2.21.1 (base commit). Owner after fan-out: Q2 lease core (sets BoardLease.EndCause where a lease ends). Q3 and Q4
// read it in their owners' end callbacks (fire team lost, dispatch refused, Treat back-off, errand lapse) through
// EndCauses.Penalised. Pure: BCL only.
namespace CrewWorkPriorities
{
    /// <summary>
    /// Why a lease ended, beside <see cref="LeaseEnd"/>'s how (2.21.1, 4c): an owner penalises a holder (a back-off, its own
    /// timeout now) only when it didn't come or got stuck, never for a reflex, an order or more urgent work. Unknown is the
    /// value before the lease core classifies an end (and with &lt;HandoverFixes endcause="false"&gt;): penalised as in 2.21.0.
    /// </summary>
    internal enum EndCause
    {
        /// <summary>Not classified: owners act as in 2.21.0 (an expiry is a no-show).</summary>
        Unknown = 0,
        /// <summary>The work was done, or no longer needed.</summary>
        Done,
        /// <summary>Granted, but its objective was never selected (the holder never set out).</summary>
        NoShow,
        /// <summary>Set out but made no progress (the arrival watchdog, or the absence budget spent).</summary>
        Stalled,
        /// <summary>Its objective gave up by itself (vanilla abandoned it).</summary>
        Failed,
        /// <summary>The holder's vanilla AI chose something it ranked higher that has no lease.</summary>
        Outranked,
        /// <summary>A reflex (fleeing a fire, own wounds) kept the holder away past its limit.</summary>
        Reflex,
        /// <summary>A player order took the holder.</summary>
        Ordered,
        /// <summary>The holder became unfit, was knocked down or is gone.</summary>
        Unfit,
        /// <summary>Its owner released it, handed it to a relief, or a player took it.</summary>
        Handed,
        /// <summary>The mod's own 2.20.7 rules put its objective at 0 or below (an unusable turret, a medic kept from the guns): not the holder's fault.</summary>
        Ruled,
        /// <summary>2.22.2 (C0, set by K4's actuator): vanilla gave up because the holder's path is unreachable (a cooldown of 180 s, Cooldowns).</summary>
        Unreachable,
        /// <summary>2.22.2 (C0, set by K4's actuator): the owner took it back (seal guard, fire range) or the risk rose above its cap (§4.7): not the holder's fault.</summary>
        Revoked,
        /// <summary>
        /// 2.22.6 (C0, SPEC-2.22.6 §3.11; K2 notes it with &lt;CareFixes rescueboard&gt; on): RescueGate's pause, the rescuer gave
        /// up on a downed patient with nothing usable (Cooldowns.RescuePause, or &lt;RescueGate wait&gt;). Never a lease's end.
        /// </summary>
        RescuePause,
        /// <summary>2.22.6 (C0, §3.11; K2): Resuscitation's failed fetch for a patient in arrest: CPR instead of the same fetch (Cooldowns.FetchFailed). Never a lease's end.</summary>
        FetchFailed,
        /// <summary>2.22.6 (C0, §3.11; K1): the Treat back-off, took the patient and didn't come (Cooldowns.TreatBackOff). Never a lease's end.</summary>
        TreatBackOff,
    }

    /// <summary>The rules on <see cref="EndCause"/> the owners share.</summary>
    internal static class EndCauses
    {
        /// <summary>
        /// The holder is to blame: a back-off or the owner's own timeout applies (Unknown, NoShow, Stalled, Failed). A reflex,
        /// an order, more urgent work, the mod's own rules, unfitness, a hand-over or done work never is.
        /// </summary>
        public static bool Penalised(EndCause cause) => cause is EndCause.Unknown or EndCause.NoShow or EndCause.Stalled or EndCause.Failed or EndCause.Unreachable;

        /// <summary>The cause in a few Traditional Chinese words, for the journal ("沒出發", "卡住", "被叫去做更急的").</summary>
        public static string Words(EndCause cause) => cause switch
        {
            EndCause.Done => "做完或不需要了",
            EndCause.NoShow => "沒出發",
            EndCause.Stalled => "卡住沒進展",
            EndCause.Failed => "做不下去",
            EndCause.Outranked => "去做原版認為更急的",
            EndCause.Reflex => "反射動作（逃生、自救）",
            EndCause.Ordered => "玩家命令",
            EndCause.Unfit => "倒下或不適合",
            EndCause.Handed => "交出去了",
            EndCause.Ruled => "規則不讓做",
            EndCause.Unreachable => "走不到",
            EndCause.Revoked => "收回（太危險或不該做了）",
            EndCause.RescuePause => "沒有能用的東西，等藥或情況變",
            EndCause.FetchFailed => "拿東西失敗，先做 CPR",
            EndCause.TreatBackOff => "剛才拿了沒去",
            _ => "原因未分類",
        };
    }
}
