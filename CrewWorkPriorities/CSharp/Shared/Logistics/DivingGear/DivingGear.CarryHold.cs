// 2.22.9 K4 (SPEC-2.22.9 §3.9, §8.y, §10; K-8): the bot's own dive trip waits while it drags a casualty out of a room that is
// turning deadly and the carry is in time on the carrier's own clock (SuitRun.CarryInTime). A suit or tank trip at
// DivePriority (Executor.Trips, 59.6) outranks the rescue, and vanilla's AIObjectiveRescue.OnDeselected deselects the dragged
// character (decompiled DedicatedServer 1.15.40.0, AIObjectiveRescue.OnDeselected; REFERENCES R132, idea only): the patient
// would be dropped mid-carry. When the carry ends or stops being in time, the trip is added at once (never a second
// casualty: the carrier's own oxygen, head under water and room clock end the hold). The tank swap also waits only while
// the worn tank outlasts the carry with the evacuation's margin.
// 2.22.9 review (board-2, skipped and recorded for 2.22.10): a trip added before the evacuation kept the carry is not
// held. Whether it drops the patient is unproven: AIObjectiveManager deselects only the previous top-level objective
// (RescueAll), and a sub-objective's OnDeselected fires only when its own parent re-sorts (official v1.15.40.0
// AIObjectiveManager.cs :263, AIObjective.cs :294; REFERENCES R136, idea only).
using Barotrauma;
using Microsoft.Xna.Framework;

namespace CrewWorkPriorities
{
    /// <summary>The dive trip held for a kept evacuation carry (2.22.9 §3.9).</summary>
    internal static partial class DivingGear
    {
        /// <summary>Dive trips held for a kept carry this round (once per carry and bot; the 潛水裝 round line's n, RESULT suit_held).</summary>
        internal static int CarryHolds { get => Mine.CarryHolds; private set => Mine.CarryHolds = value; }

        /// <summary>Holds that ended with the carry still under way but no longer in time (逾時放行: the round line's m).</summary>
        internal static int CarryHoldsTimedOut { get => Mine.CarryHoldsTimedOut; private set => Mine.CarryHoldsTimedOut = value; }

        /// <summary>
        /// Self-check 潛水裝 (a) and (b) faults this round: a dive trip added while the hold applied, or a trip held while the
        /// carrier's own clock was shorter than the carry (must stay 0; each one is a Problem line).
        /// </summary>
        internal static int CarryHoldFaults { get => Mine.CarryHoldFaults; private set => Mine.CarryHoldFaults = value; }

        /// <summary>The last fault's words (null: none this round), for cwp_check.</summary>
        internal static string CarryHoldFault { get => Mine.CarryHoldFault; private set => Mine.CarryHoldFault = value; }

        /// <summary>
        /// The trip (a tank swap when <paramref name="lowTank"/>, worn tank at <paramref name="level"/> %, else a suit or mask)
        /// waits this second for the bot's kept carry: true while it does. The hold's start and its end by time-out are one
        /// Detail line each ([CWP 潛水裝]); the bot already said evac.carry for the room.
        /// </summary>
        private static bool HeldForCarry(Character c, DiveState state, bool lowTank, float level, double now)
        {
            bool hold = SuitRun.CarryInTime(c) && (!lowTank || TankOutlasts(c, state, level));
            if (hold)
            {
                float left = SuitRun.CarryLeft(c, out float lethal);
                if (c.IsLowInOxygen || !(left < lethal)) { Fault(c, $"{c.Name} 的換裝被延後，但自己的時間（{lethal:0} 秒）比拖人出去（{left:0} 秒）短"); }
                if (double.IsNaN(state.CarryHeldSince))
                {
                    state.CarryHeldSince = now;
                    state.CarryHeldTank = lowTank;
                    CarryHolds++;
                    string patient = SuitRun.CarriedBy(c)?.Name ?? "傷患";
                    Log.Detail(LogArea.Damage, $"[CWP 潛水裝] {c.Name} 抱著 {patient} 撤離中（還有 {left:0} 秒），{(lowTank ? "換氧氣瓶" : "穿潛水裝")}延後", Color.LightBlue);
                }
                return true;
            }
            if (double.IsNaN(state.CarryHeldSince)) { return false; }
            state.CarryHeldSince = double.NaN;
            if (SuitRun.CarriedBy(c) == null) { return false; }
            CarryHoldsTimedOut++;
            Log.Detail(LogArea.Damage, $"[CWP 潛水裝] {c.Name} → 撤離逾時，先{(state.CarryHeldTank ? "換氧氣瓶" : "換裝")}", Color.Orange);
            return false;
        }

        /// <summary>The worn tank lasts past the carry with the evacuation's margin (its drain rate unknown: it does).</summary>
        private static bool TankOutlasts(Character c, DiveState state, float level)
        {
            if (!(state.TankRate > 0f)) { return true; }
            float carry = SuitRun.CarryLeft(c, out _);
            return !float.IsNaN(carry) && level / state.TankRate > carry + Fixes.EvacMargin.Value;
        }

        /// <summary>
        /// Self-check 潛水裝 (a): a dive trip was just added; the hold must not have applied to it. 2.22.9 review (board-5): the
        /// same test as <see cref="HeldForCarry"/> (a low tank that runs out before the carry ends is swapped: never a second casualty).
        /// </summary>
        private static void CheckTripAdded(Character c, DiveState state, bool lowTank, float level)
        {
            if (SuitRun.CarryInTime(c) && (!lowTank || TankOutlasts(c, state, level))) { Fault(c, $"{c.Name} 拖著傷患、時間也來得及，卻還是加了換裝的行程"); }
        }

        /// <summary>One self-check fault: counted, and a Problem line (自檢 潛水裝).</summary>
        private static void Fault(Character c, string what)
        {
            CarryHoldFaults++;
            CarryHoldFault = what;
            Log.Problem(LogArea.Damage, $"[CWP 潛水裝] {what}（自檢 潛水裝）", Color.Red);
        }

        /// <summary>The 潛水裝 round line's hold part: "潛水裝：抱傷患時延後換裝 n 次（逾時放行 m）" ("" when none was held).</summary>
        internal static string CarryHoldLine() =>
            CarryHolds == 0 ? "" : $"潛水裝：抱傷患時延後換裝 {CarryHolds} 次（逾時放行 {CarryHoldsTimedOut}）";

        /// <summary>The [CWP RESULT] field: " suit_held=n".</summary>
        internal static string CarryHoldFields() => $" suit_held={CarryHolds}";

        /// <summary>Round start: the hold's counts.</summary>
        private static void ResetCarryHold()
        {
            CarryHolds = CarryHoldsTimedOut = CarryHoldFaults = 0;
            CarryHoldFault = null;
        }
    }
}
