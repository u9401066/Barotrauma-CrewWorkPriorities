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
        /// <summary>2.22.7 (C0, SPEC-2.22.7 §3.7 W5): nowhere to put it (Tidy, FloorSweep; Cooldowns.NoPlace). Never a lease's end.</summary>
        NoPlace,
        /// <summary>2.22.7 (C0, §3.7): an item kind kept failing (FloorSweep's prefab fails; Cooldowns.PrefabFails). Never a lease's end.</summary>
        PrefabFails,
        /// <summary>
        /// 2.22.7 (C0, §3.7): someone else took it first (Extinguishers; Cooldowns.Taken). 2.26.0: also a lease's end, when somebody else
        /// has the thing the holder was to carry (Actuator.Watch).
        /// </summary>
        Taken,
        /// <summary>2.22.7 (C0, §3.7): a spare that doesn't fit or is spent (Refuel; Cooldowns.BadSpare). Never a lease's end.</summary>
        BadSpare,
        /// <summary>2.22.7 (C0, §3.7): the player or the holder said no (Lending, Sidearm; Cooldowns.Refused). Never a lease's end.</summary>
        Refused,
        /// <summary>2.22.7 (C0, §3.7): no ammunition for the sidearm yet (Sidearm; Cooldowns.RetryAmmo). Never a lease's end.</summary>
        RetryAmmo,
        /// <summary>2.22.7 (C0, §3.7): the turret's ammo run just ran (TurretAmmo; Cooldowns.TurretRun). Never a lease's end.</summary>
        TurretRun,
        /// <summary>2.22.7 (C0, §3.7): a craft to try again later (HuskCure; Cooldowns.CraftRetry). Never a lease's end.</summary>
        CraftRetry,
        /// <summary>2.22.7 (C0, §3.9): a known able hostile at a salvage site (Cooldowns.SiteHostile). Never a lease's end.</summary>
        SiteHostile,
        /// <summary>2.22.8 (C0, SPEC-2.22.8 §3.3): the door gate refused a Job write (a player's touch, not the winner; Cooldowns.DoorRefused).</summary>
        DoorRefused,
        /// <summary>2.22.8 (C0, §3.5): the door's button is only on the other side for this bot (Cooldowns.ButtonOtherSide).</summary>
        ButtonOtherSide,
        /// <summary>2.22.8 (C0, §3.1): no extinguisher this bot can reach in time (Cooldowns.NoExtinguisher).</summary>
        NoExtinguisher,
        /// <summary>2.22.8 (C0, §3.9): the welding tool's fuel ran out mid-seal (Cooldowns.WeldDry).</summary>
        WeldDry,
        /// <summary>2.22.8 (C0, §3.8): a closed relay was asked about; the question is not asked again soon (Cooldowns.RelayAsk). Never a lease's end.</summary>
        RelayAsk,
        /// <summary>
        /// 2.22.9 (C0, SPEC-2.22.9 §3.1): the kind was isolated for the round (WorkBoard.Isolate: strikes or the actuator's
        /// misses), so vanilla's own objectives act. Never the holder's fault.
        /// </summary>
        Isolated,
    }

    /// <summary>The rules on <see cref="EndCause"/> the owners share.</summary>
    internal static partial class EndCauses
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
            EndCause.NoPlace => "沒有地方放",
            EndCause.PrefabFails => "這種東西一直失敗",
            EndCause.Taken => "別人先拿了",
            EndCause.BadSpare => "備品不能用",
            EndCause.Refused => "被拒絕",
            EndCause.RetryAmmo => "還沒有彈藥，晚點再試",
            EndCause.TurretRun => "剛送過彈",
            EndCause.CraftRetry => "晚點再做",
            EndCause.SiteHostile => "現場有敵人或怪物",
            EndCause.DoorRefused => "門不讓寫（玩家剛動或不是決定）",
            EndCause.ButtonOtherSide => "按鈕在另一邊",
            EndCause.NoExtinguisher => "拿不到滅火器",
            EndCause.WeldDry => "焊料用完",
            EndCause.RelayAsk => "已問過玩家繼電器",
            EndCause.Isolated => "這類工作本回合交給原版",
            _ => "原因未分類",
        };
    }
}
