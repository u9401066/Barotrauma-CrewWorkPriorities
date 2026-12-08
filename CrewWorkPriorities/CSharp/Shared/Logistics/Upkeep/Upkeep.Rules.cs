namespace CrewWorkPriorities
{
    /// <summary>
    /// The home upkeep's decisions on plain values: what the dispatcher acts on and what the smoke check reports per real
    /// device, bot and spare, so both say the same.
    /// </summary>
    internal static partial class Upkeep
    {
        /// <summary>Vanilla repairs only with at least this much success (AIObjectiveRepairItems.RequiredSuccessFactor): "skilled".</summary>
        internal const float SkilledEnough = AIObjectiveRepairItems.RequiredSuccessFactor;

        /// <summary>Why home isn't quiet (null: it is), on plain values.</summary>
        internal static string Quiet(bool combat, bool boarded, bool damageControl, bool fire) =>
            combat ? "戰鬥中" : boarded ? "有敵人登艦" : damageControl ? "損管中" : fire ? "船上失火" : null;

        /// <summary>
        /// Why a device isn't overhauled now (null: it is a target): the overhaul off, not docked where nothing wears out,
        /// home not quiet, broken (vanilla's own repair), below vanilla's threshold (vanilla's repair, once reported), at or
        /// above the overhaul line, nobody has been in its room this stay, someone is on it already, or set aside for a while.
        /// </summary>
        internal static string OverhaulWhyNot(float overhaul, bool docked, string busy, float condition, bool broken, bool belowThreshold, bool seen,
            bool beingFixed, bool skipped)
        {
            if (overhaul <= 0f) { return "整修關閉"; }
            if (!docked) { return "沒有停靠在不會損耗的地方"; }
            if (busy != null) { return busy; }
            if (broken) { return "壞了，原版的維修處理"; }
            if (belowThreshold) { return "低於原版的維修門檻，原版的維修處理"; }
            if (condition >= overhaul) { return $"已經 {condition:0}%（{overhaul:0}% 以上不整修）"; }
            if (!seen) { return "這次停靠還沒人進過那個房間"; }
            if (beingFixed) { return "已經有人在修"; }
            return skipped ? "剛剛修不成，先放著" : null;
        }

        /// <summary>
        /// Why a bot doesn't take an overhaul (null: it may): not ours, can't work, not at home, under an order, busy with
        /// something that ranks as high, not skilled enough for vanilla to repair it at all, no repair job in its profile,
        /// or the station gate (the sub first, the cap, the sub watch).
        /// </summary>
        internal static string OverhaulBotWhyNot(bool managed, bool available, bool atHome, bool ordered, float currentPriority, float overhaulPriority,
            float skill, bool repairJob, string gate)
        {
            if (!managed) { return "不是 CWP 管的 bot"; }
            if (!available || !atHome) { return "不在家或不能做事"; }
            if (ordered) { return "有命令在身"; }
            if (currentPriority >= overhaulPriority) { return "在做更重要的事"; }
            if (!repairJob) { return "工作清單沒有維修"; }
            if (skill < SkilledEnough) { return $"技能不夠（成功率 {skill:0.00}）"; }
            return gate;
        }

        /// <summary>Who walks the upkeep round: the engineer, the mechanic or the assistant (by job, vanilla's own identifiers).</summary>
        internal static bool RoundJob(string job) => job == "engineer" || job == "mechanic" || job == "assistant";

        /// <summary>
        /// The restock goes on for a kind of station spare: it is below the station's reserve, or a restock already under
        /// way hasn't reached reserve + <paramref name="extra"/> yet (filled in one go, not one bottle each time it dips).
        /// </summary>
        internal static bool RestockMore(bool filling, int have, int reserve, int extra) => have < reserve || (filling && have < reserve + extra);

        /// <summary>What the sub keeps of a kind before the station gets any: its readiness list's count, plus the medic's share of a medical ingredient.</summary>
        internal static int SubKeep(int readinessKeep, bool medicalIngredient, int medKeep) => readinessKeep + (medicalIngredient ? medKeep : 0);
    }
}
