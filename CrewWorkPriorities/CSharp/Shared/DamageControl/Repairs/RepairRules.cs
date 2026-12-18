using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's repairs, changed: who may repair what, in which order, and when a device is good enough for now.</summary>
    internal static partial class RepairRules
    {
        internal static Module Register() => new Module("維修規則")
        {
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveRepairItems), "GetTargetPriority", typeof(RepairRules), postfix: nameof(RepairItemsTargetPriorityPostfix), args: Type.EmptyTypes);
                p.Patch(typeof(AIObjectiveFixLeaks), "GetTargetPriority", typeof(RepairRules), postfix: nameof(FixLeaksTargetPriorityPostfix), args: Type.EmptyTypes);
                p.Patch(typeof(AIObjectiveRepairItems), "GetTargetPriority", typeof(RepairRules), prefix: nameof(RepairGatePrefix), args: new[] { typeof(Item), typeof(Character), typeof(float) });
                p.Patch(typeof(AIObjectiveRepairItems), "IsValidTarget", typeof(RepairRules), postfix: nameof(RepairTargetPostfix), args: new[] { typeof(Item) });
                // Loop sub-objectives are re-ranked through GetPriority() (SortSubObjectives), not CalculatePriority().
                p.Patch(typeof(AIObjectiveRepairItem), "GetPriority", typeof(RepairRules), postfix: nameof(DamageControlPriorityPostfix));
                p.Patch(typeof(AIObjectiveFixLeak), "GetPriority", typeof(RepairRules), postfix: nameof(DamageControlPriorityPostfix));
                p.Patch(typeof(AIObjectiveRepairItem), "CheckObjectiveState", typeof(RepairRules), postfix: nameof(TriagePostfix));
                // A repair ended before the device is whole (yielded, triage) keeps it reported for everyone.
                p.Patch(typeof(AIObjectiveRepairItems), "OnObjectiveCompleted", typeof(RepairRules), prefix: nameof(RepairCompletedPrefix), args: new[] { typeof(AIObjective), typeof(Item) });
                // 2.22.2 (K4, SPEC M5): the overhaul's band postfix (patch 21) is gone: the overhaul runs through the actuator.
                // 2.22.6.1 (power-6, <ShipFixes fuelgens>): vanilla's "charge batteries" leaves fuel generators alone.
                p.Patch(typeof(AIObjectiveChargeBatteries), "IsValidTarget", typeof(RepairRules), postfix: nameof(ChargeTargetPostfix), args: new[] { typeof(Barotrauma.Items.Components.PowerContainer) });
            }
        };

        /// <summary>
        /// Vanilla drops autonomous repairs to 0 while "enough" other bots are repairing anything at all,
        /// even when their specialty (mechanical vs electrical) can't touch our targets. Managed bots
        /// keep repairing what they're qualified for; items already being fixed by someone are excluded anyway.
        /// </summary>
        public static void RepairItemsTargetPriorityPostfix(AIObjectiveRepairItems __instance, ref float __result)
        {
            try
            {
                if (__result > 0f || !Config.Enabled || !Config.IsAuthority) { return; }
                var character = __instance.character;
                var manager = __instance.objectiveManager;
                if (manager == null || !Config.IsManagedBot(character) || Config.GetProfile(character) == null) { return; }
                if (manager.IsOrder(__instance) || __instance.Targets.Count == 0) { return; }
                // Our station's devices only through the station gate (2.20.6: the sub first, the cap, the sub watch).
                __result = __instance.Targets.Where(t => Dispatch.MayRepairAt(character, t)).Sum(t => AIObjectiveRepairItems.GetTargetPriority(t, character, AIObjectiveRepairItems.RequiredSuccessFactor));
            }
            catch (Exception e) { ModLog.Error("RepairItems.GetTargetPriority", e); }
        }

        /// <summary>
        /// Vanilla drops autonomous leak sealing to 0 while "enough" others seal (more than five, or three quarters of the
        /// crew, or as many as this bot has outer leaks among its targets). A bot given the sealing job by damage control
        /// (<see cref="Dispatch"/>) keeps sealing, and so does a welder the seal guard gave a room, with or without damage
        /// control: its targets are that room's breaches only, so vanilla's "as many others as my leaks" would stop it as
        /// soon as a welder is on another room. The guard itself keeps the numbers down: a few per room and ship-wide about
        /// as many as vanilla lets join (<see cref="SealGuard"/>; up to 2.19.1 it was one per breach, however many).
        /// </summary>
        public static void FixLeaksTargetPriorityPostfix(AIObjectiveFixLeaks __instance, ref float __result)
        {
            try
            {
                if (__result > 0f || !Config.Enabled || !Config.IsAuthority) { return; }
                var manager = __instance.objectiveManager;
                if (manager == null || manager.IsOrder(__instance) || __instance.Targets.Count == 0) { return; }
                // 2.22.4 (§10.2): which half decided, metered once per second (the Dispatch half is P2, the guard's half stays).
                if (Dispatch.DutyOf(__instance.character) == Dispatch.Duty.Seal) { OldPathMeter.NoteA2Dispatch(); }
                else if (SealGuard.Allotted(__instance.character)) { OldPathMeter.NoteA2Seal(); }
                else { return; }
                __result = __instance.Targets.Sum(t => AIObjectiveFixLeaks.GetLeakSeverity(t));
            }
            catch (Exception e) { ModLog.Error("FixLeaks.GetTargetPriority", e); }
        }

        /// <summary>
        /// Damage control: when no available bot is skilled enough for a critical device, managed bots repair it anyway
        /// (a failed attempt only zaps them), like a player would rather than wait for the sub to die. With the
        /// dispatch, only the bot given that device.
        /// </summary>
        public static void RepairGatePrefix(Item item, Character character, ref float requiredSuccessFactor)
        {
            if (requiredSuccessFactor > 0f && DamageControl.IsEmergency(item) && Config.IsManagedBot(character) && Dispatch.MayForce(character, item))
            {
                requiredSuccessFactor = 0f;
                // 2.22.4 (§10.2): the P1 forced repair, metered once per second.
                OldPathMeter.NoteA3();
            }
        }

        /// <summary>
        /// Managed bots leave electronics that corrode under water alone until the room is pumped out: repaired with the
        /// leaks still open they break again right away and the electrician never gets to the leaks. Orders still go.
        /// A device the bot set aside (triage) waits until no critical device is out any more. During damage control the
        /// reactor is only for the bot given the power job (<see cref="Dispatch"/>). Nothing in a compartment being shut in
        /// for its fire (<see cref="FireSafety.ShutIn"/>): the bots were just taken out of it. A device in our station only
        /// through the station gate (2.20.6, <see cref="Dispatch.MayRepairAt"/>).
        /// </summary>
        public static void RepairTargetPostfix(AIObjectiveRepairItems __instance, Item item, ref bool __result)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority) { return; }
                // 2.22.2 (K4, SPEC M5): the overhaul no longer passes vanilla's "nearly full" check here (it runs through the actuator).
                if (!__result) { return; }
                var manager = __instance.objectiveManager;
                if (manager == null || !Config.IsManagedBot(__instance.character) || manager.IsOrder(__instance)) { return; }
                if (DamageControl.IsDeferred(item, __instance.character) || Dispatch.KeepsOffReactor(__instance.character, item) || Denied(__instance.character, item, quiet: false) != null ||
                    Actuator.Repairing(item, __instance.character)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("RepairItems.IsValidTarget", e); }
        }

        /// <summary>
        /// A repair that ended before the device is whole (yielded to another repairer, triage) keeps it reported.
        /// Vanilla un-reports it for everyone, so the one still repairing drops it too and they take turns forever.
        /// </summary>
        public static bool RepairCompletedPrefix(Item target)
        {
            try { return target == null || target.Removed || target.IsFullCondition || !Config.Enabled; }
            catch (Exception e)
            {
                ModLog.Error("RepairItems.OnObjectiveCompleted", e);
                return true;
            }
        }

        /// <summary>
        /// Triage (damage control): vanilla repairs a device to full before moving on, so a second dead pump or a dead
        /// junction box on the supply path waits while the first goes from 30% to 100%. Once the device in hand works
        /// again (≥ 30%) and another critical device this bot can fix is still out (and ranks higher now), it counts as
        /// done for now; the bot comes back to top it up once nothing is out any more.
        /// </summary>
        public static void TriagePostfix(AIObjectiveRepairItem __instance, ref bool __result)
        {
            try
            {
                if (__result || !DamageControl.HasOutage || !Config.Enabled || !Config.IsAuthority) { return; }
                var item = __instance.Item;
                var character = __instance.character;
                var manager = __instance.objectiveManager;
                if (item == null || character == null || manager == null || item.ConditionPercentage < DamageControl.TriageCondition) { return; }
                if (!Config.IsManagedBot(character) || manager.HasOrder<AIObjectiveRepairItems>()) { return; }
                if (!AIObjectiveRepairItem.IsRepairing(character, item)) { return; }
                var repairs = manager.GetObjective<AIObjectiveRepairItems>();
                if (repairs == null || !repairs.SubObjectives.Contains(__instance)) { return; }
                var next = DamageControl.NextOutage(item, character, repairs);
                if (next == null) { return; }
                foreach (var repairable in item.Repairables)
                {
                    if (repairable.CurrentFixer == character) { repairable.StopRepairing(character); }
                }
                if (character.SelectedItem == item) { character.SelectedItem = null; }
                __result = true;
                Log.Line($"[CWP] {character.Name}：{item.Name} 修到 {item.ConditionPercentage:0}% 已恢復運作 → 先去修 {next.Name}（損毀），全部恢復後再回來補滿", Color.LightBlue);
            }
            catch (Exception e) { ModLog.Error("RepairItem.CheckObjectiveState", e); }
        }

        public static void DamageControlPriorityPostfix(AIObjective __instance, ref float __result)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || __result <= 0f || __instance.Abandon) { return; }
                // 2.22.2 (K4, SPEC M5): an actuated duty, the overhaul or a take-over ranks by its lease's band or its run's value.
                if (Executor.CwpOwned(__instance)) { return; }
                // A station repair or weld in hand the station gate no longer allows (2.20.6: the sub needs hands, a
                // recall): released at once, as vanilla preempts.
                if (Dispatch.StationDenied(__instance))
                {
                    PriorityRules.Set(__instance, ref __result, 0f);
                    return;
                }
                // Not this bot's room this second (SealGuard): at once, before vanilla's next look at its targets.
                if (__instance is AIObjectiveFixLeak fix && SealGuard.Denies(__instance.character, fix.Leak))
                {
                    PriorityRules.Set(__instance, ref __result, 0f);
                    return;
                }
                bool active = DamageControl.Active;
                // 2.22.2 (K4, SPEC M5): with the duties actuated the loops' own sub-objectives keep vanilla's order (the rings, A5/A6, off).
                if (Dispatch.Actuated || (!active && __instance is not AIObjectiveRepairItem)) { return; }
                var manager = __instance.objectiveManager;
                var character = __instance.character;
                if (manager == null || !Config.IsManagedBot(character)) { return; }
                bool ordered = __instance is AIObjectiveFixLeak ? manager.HasOrder<AIObjectiveFixLeaks>() : manager.HasOrder<AIObjectiveRepairItems>();
                if (ordered) { return; }
                if (!active)
                {
                    // Vanilla ranks by damage; a device that still works fully at that damage (a worn junction box)
                    // waits behind one that is losing output (an oxygen generator, an engine).
                    float urgency = DamageControl.Urgency(((AIObjectiveRepairItem)__instance).Item);
                    if (urgency < 1f && !InHand(__instance, character)) { PriorityRules.Set(__instance, ref __result, __result * urgency); }
                    return;
                }
                // Damage control: inside the task, work from the base outward, critical systems first (A5/A6, P1: metered once per second).
                OldPathMeter.NoteA56();
                float weight = DamageControl.Weight(__instance);
                float scaled = __result * weight;
                if (__instance is AIObjectiveRepairItem)
                {
                    // Vanilla's distance and skill factors let a broken door next to the bot outrank a distant reactor;
                    // let the damage-control order dominate and keep vanilla only as a tie-breaker.
                    float max = AIObjectiveManager.LowestOrderPriority - 3f;
                    scaled = max * weight * (0.75f + 0.25f * Math.Min(__result / max, 1f));
                }
                // The leak/device already in hand never drops below its own priority (no flip-flopping).
                PriorityRules.Set(__instance, ref __result, InHand(__instance, character) ? Math.Max(__result, scaled) : scaled);
            }
            catch (Exception e) { ModLog.Error("DamageControl.GetPriority", e); }
        }

        /// <summary>
        /// 2.22.2 (K4, SPEC M5): the repair filter above as one call (the actuated repair duty's abort, the damage board's cell):
        /// true when the bot may repair <paramref name="item"/> now.
        /// </summary>
        internal static bool Allowed(Character bot, Item item) => Denied(bot, item, quiet: true) == null;

        /// <summary>
        /// Why the repair filter keeps the bot off the device now (null: it may): corroding under water until pumped out, in a
        /// compartment shut in for its fire, the station gate, a tethered bot's leash. <paramref name="quiet"/>: the station
        /// gate doesn't write its line.
        /// </summary>
        internal static string Denied(Character bot, Item item, bool quiet)
        {
            if (item == null || bot == null) { return "沒有裝置"; }
            if (DamageControl.WaitsForPumps(item)) { return "泡在水裡，等抽乾"; }
            if (FireSafety.ShutIn(item.CurrentHull)) { return "艙段因火封閉"; }
            if (!Dispatch.MayRepairAt(bot, item, quiet)) { return "哨站不給修"; }
            if (Roster.TetherBlocks(bot, item.CurrentHull)) { return "離崗位太遠"; }
            return null;
        }

        private static bool InHand(AIObjective objective, Character character) =>
            objective.SubObjectives.Any() ||
            (objective is AIObjectiveRepairItem repair && AIObjectiveRepairItem.IsRepairing(character, repair.Item));
    }
}
