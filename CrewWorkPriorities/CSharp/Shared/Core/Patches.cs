using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    internal static class Patches
    {
        internal static void Log(string where, Exception e) =>
            DebugConsole.NewMessage($"[CWP] {where}: {e.Message}", Color.Orange);

        public static void CreateAutonomousObjectivesPostfix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (!Config.IsAuthority || !Config.IsManagedBot(___character) || Config.GetProfile(___character) == null) { return; }
                TaskSpawner.PurgeVanillaDelayed(__instance);
                TaskSpawner.EnsureTasks(__instance, ___character, force: true);
            }
            catch (Exception e) { Log("CreateAutonomousObjectives", e); }
        }

        public static void SortObjectivesPrefix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (!Config.IsAuthority) { return; }
                Config.PollForChanges();
                // Every feature's per-bot hook, in order, each isolated from the others' errors (see Modules).
                Modules.Tick(__instance, ___character);
            }
            catch (Exception e) { Log("SortObjectives", e); }
        }

        private const float FriendlyRetreatTime = 3f;

        /// <summary>
        /// Hit by a crewmate or the player (a grenade, a stray shot), vanilla backs off from them for 10 seconds above
        /// every task. Managed bots get back to work after <see cref="FriendlyRetreatTime"/>; being hit again starts a
        /// new retreat. Attackers who lost their mind (psychosis, husk) keep the vanilla retreat.
        /// </summary>
        internal static void ShortenFriendlyRetreat(AIObjectiveManager manager, Character character)
        {
            if (!Config.IsManagedBot(character)) { return; }
            foreach (var objective in manager.Objectives)
            {
                if (objective is not AIObjectiveCombat combat || combat.Mode != AIObjectiveCombat.CombatMode.Retreat) { continue; }
                var enemy = combat.Enemy;
                if (enemy == null || enemy.TeamID != character.TeamID || combat.coolDownTimer <= FriendlyRetreatTime) { continue; }
                if (enemy.AIController is HumanAIController enemyAI && enemyAI.IsMentallyUnstable) { continue; }
                combat.coolDownTimer = FriendlyRetreatTime;
                DebugConsole.NewMessage($"[CWP] {character.Name}：被 {enemy.Name} 誤傷，躲開 {FriendlyRetreatTime:0} 秒後回去工作（原版 10 秒）", Color.LightBlue);
            }
        }

        public static void SortObjectivesPostfix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (Config.Trace && Config.IsAuthority)
                {
                    long started = Perf.Begin();
                    Reports.Trace(__instance, ___character);
                    Perf.End(Perf.Trace, started);
                }
            }
            catch (Exception e) { Log("Trace", e); }
            try
            {
                if (Config.Trace && Config.IsAuthority)
                {
                    long started = Perf.Begin();
                    Incidents.Update();
                    Perf.End(Perf.IncidentLog, started);
                }
            }
            catch (Exception e) { Log("Incidents", e); }
        }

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
                __result = __instance.Targets.Sum(t => AIObjectiveRepairItems.GetTargetPriority(t, character, AIObjectiveRepairItems.RequiredSuccessFactor));
            }
            catch (Exception e) { Log("RepairItems.GetTargetPriority", e); }
        }

        /// <summary>
        /// Damage control: when no available bot is skilled enough for a critical device, managed bots repair it anyway
        /// (a failed attempt only zaps them), like a player would rather than wait for the sub to die.
        /// </summary>
        public static void RepairGatePrefix(Item item, Character character, ref float requiredSuccessFactor)
        {
            if (requiredSuccessFactor > 0f && DamageControl.IsEmergency(item) && Config.IsManagedBot(character)) { requiredSuccessFactor = 0f; }
        }

        /// <summary>
        /// Managed bots leave electronics that corrode under water alone until the room is pumped out: repaired with the
        /// leaks still open they break again right away and the electrician never gets to the leaks. Orders still go.
        /// A device the bot set aside (triage) waits until no critical device is out any more.
        /// </summary>
        public static void RepairTargetPostfix(AIObjectiveRepairItems __instance, Item item, ref bool __result)
        {
            try
            {
                if (!__result || !Config.Enabled || !Config.IsAuthority) { return; }
                var manager = __instance.objectiveManager;
                if (manager == null || !Config.IsManagedBot(__instance.character) || manager.IsOrder(__instance)) { return; }
                if (DamageControl.WaitsForPumps(item) || DamageControl.IsDeferred(item, __instance.character)) { __result = false; }
            }
            catch (Exception e) { Log("RepairItems.IsValidTarget", e); }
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
                Log("RepairItems.OnObjectiveCompleted", e);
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
                DebugConsole.NewMessage($"[CWP] {character.Name}：{item.Name} 修到 {item.ConditionPercentage:0}% 已恢復運作 → 先去修 {next.Name}（損毀），全部恢復後再回來補滿", Color.LightBlue);
            }
            catch (Exception e) { Log("RepairItem.CheckObjectiveState", e); }
        }

        public static void DamageControlPriorityPostfix(AIObjective __instance, ref float __result)
        {
            try
            {
                if (!Config.Enabled || !Config.IsAuthority || __result <= 0f || __instance.Abandon) { return; }
                bool active = DamageControl.Active;
                if (!active && __instance is not AIObjectiveRepairItem) { return; }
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
                    if (urgency < 1f && !InHand(__instance, character)) { Set(__instance, ref __result, __result * urgency); }
                    return;
                }
                // Damage control: inside the task, work from the base outward, critical systems first.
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
                Set(__instance, ref __result, InHand(__instance, character) ? Math.Max(__result, scaled) : scaled);
            }
            catch (Exception e) { Log("DamageControl.GetPriority", e); }
        }

        public static void CalculatePriorityPostfix(AIObjective __instance, ref float __result)
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            long started = Perf.Begin();
            Rank(__instance, ref __result);
            Perf.End(Perf.Priorities, started);
        }

        private static void Rank(AIObjective __instance, ref float __result)
        {
            var manager = __instance.objectiveManager;
            var character = __instance.character;
            if (manager == null || !Config.IsManagedBot(character)) { return; }
            if (__instance is AIObjectiveFixLeak || __instance is AIObjectiveRepairItem) { return; }
            if (manager.IsOrder(__instance) || !manager.Objectives.Contains(__instance)) { return; }
            // Badly hurt: what can wait drops below going to the medic (Casualty).
            if (__result > Casualty.DeferredPriority && Casualty.Defers(character, __instance))
            {
                Set(__instance, ref __result, Casualty.DeferredPriority);
                return;
            }

            float original = __result;
            if (__instance is AIObjectiveCombat combat)
            {
                if (original > 0f && RetreatInside(combat, manager, character)) { Set(__instance, ref __result, 0f); }
                else if (original > 0f && combat.Mode is AIObjectiveCombat.CombatMode.Defensive or AIObjectiveCombat.CombatMode.Retreat &&
                    RearAid.Holds(manager, character))
                {
                    Set(__instance, ref __result, 0f);
                }
                return;
            }
            if (__instance is AIObjectiveFindSafety)
            {
                // Out in the water on a rescue, suited: the way in is with the patient, not alone.
                if (original > 0f && OutsideRescue.KeepsOut(character))
                {
                    Set(__instance, ref __result, 0f);
                    return;
                }
                // Escorting the player out there (suited, breathing): stay with them, as vanilla followers do.
                if (original > 0f && Escort.KeepsOut(character, (AIObjectiveFindSafety)__instance))
                {
                    Set(__instance, ref __result, 0f);
                    return;
                }
                if (original > 0f && RearAid.Holds(manager, character) && RearAid.SafeButForEnemies(character, character.CurrentHull))
                {
                    Set(__instance, ref __result, 0f);
                    return;
                }
                // Outside, cutting the way in is the way to safety.
                if (original >= SelfRescue.Priority && character.CurrentHull == null && SelfRescue.IsBreaching(character))
                {
                    Set(__instance, ref __result, SelfRescue.Priority - 1f);
                    return;
                }
                // Water coming in and the bot on its way to a diving suit: fleeing a wet (not yet deadly) room only to
                // come back for the suit seconds later loses the race with the water. Vanilla still takes over once
                // the bot runs short of air, the pressure turns lethal or there is fire.
                if (original > Managed.DivePriority && DivingGear.FetchingDivingGear(manager, character) && !character.IsLowInOxygen &&
                    character.CurrentHull is Hull hull && hull.LethalPressure <= 0f && hull.FireSources.Count == 0)
                {
                    Set(__instance, ref __result, Managed.DivePriority - 0.1f);
                }
                return;
            }
            if (original >= AIObjectiveManager.EmergencyObjectivePriority) { return; }
            // Battle stations outrank repairs: someone has to shoot back (not at a turret vanilla can't use now).
            if (Gunnery.IsPost(__instance))
            {
                if (original > 0f) { Set(__instance, ref __result, Gunnery.Settings.CombatPriority); }
                return;
            }
            if (Gunnery.IsWatch(__instance))
            {
                if (original > 0f) { Set(__instance, ref __result, Gunnery.Priority(character, __instance)); }
                return;
            }
            // Helm watch: while the player is away from the helm (a crisis releases it, see HelmWatch).
            if (HelmWatch.IsWatch(__instance))
            {
                if (!__instance.Abandon) { Set(__instance, ref __result, HelmWatch.PlayerAtHelm() ? 0f : HelmWatch.Settings.Priority); }
                return;
            }

            if (Managed.TryGet(__instance, out var managed))
            {
                float gear = Managed.PriorityFor(managed);
                // Medicine is never deferred: a bandage or morphine at hand buys time for the next casualty.
                if (DamageControl.Active && !managed.Medical && managed.Kind is GearKind.Carry or GearKind.Wear or GearKind.Return or GearKind.Stow or GearKind.Stock) { gear = Math.Min(gear, Config.MinPriority); }
                // Otherwise the bot flip-flops between the cabinet and the repairs and never gets there.
                else if (DamageControl.Active && managed.Medical && manager.CurrentObjective == __instance) { gear = Math.Max(gear, Managed.MedicalTripPriority); }
                Set(__instance, ref __result, gear);
                return;
            }
            // 1.15: vanilla stores what it takes out (a spent fuel rod, a swapped tank) with a priority cleanup job of its
            // own (up to ~53); during damage control that waits like the rest of the tidying.
            if (__instance is AIObjectiveCleanupItem && DamageControl.Active)
            {
                if (original > Config.MinPriority) { Set(__instance, ref __result, Config.MinPriority); }
                return;
            }
            // FindSafety, Idle, Combat etc. keep vanilla behaviour.
            if (!OrderPrefab.Prefabs.ContainsKey(__instance.Identifier)) { return; }
            var profile = Config.GetProfile(character);
            if (profile == null) { return; }
            if (__instance is AIObjectiveRescueAll rescue && rescue.Targets.Contains(character))
            {
                // Burns from the fire being fought wait until it's out, unless they get serious or someone is down.
                if (FireFighting.Active && original > FireFighting.Priority && FireFighting.IsAssigned(character) &&
                    AIObjectiveRescueAll.GetVitalityFactor(character) >= Math.Max(CriticalVitality, profile.SelfCare ?? 0f) &&
                    !rescue.Targets.Any(t => t != character && t.IsIncapacitated))
                {
                    Set(__instance, ref __result, FireFighting.Priority - 0.1f);
                }
                return;
            }

            var entry = profile.Find(__instance, out _);
            if (entry == null)
            {
                if (Config.DisableUnlisted) { Set(__instance, ref __result, 0f); }
                return;
            }
            // The fire team is complete: one more only empties another extinguisher.
            if (__instance is AIObjectiveExtinguishFires && original > 0f && !manager.IsOrder(__instance) && FireFighting.HoldsBack(character))
            {
                Set(__instance, ref __result, 0f);
                return;
            }
            // Fire alarm: the bots picked for the fire put it out before anything else they'd do on their own.
            if (__instance is AIObjectiveExtinguishFires && original > 0f && FireFighting.IsAssigned(character))
            {
                Set(__instance, ref __result, Math.Max(Config.PriorityFor(profile, entry), FireFighting.Priority));
                return;
            }
            if (!TaskSpawner.IsActive(entry))
            {
                Set(__instance, ref __result, 0f);
                return;
            }
            var reactor = (__instance as AIObjectiveOperateItem)?.Component as Reactor;
            var need = reactor == null ? DamageControl.ReactorNeed.None : DamageControl.Need(reactor.Item);
            var hand = need == DamageControl.ReactorNeed.None ? null : DamageControl.ReactorHand(reactor.Item);
            // Nothing to do for this task right now -> let the next one run. Vanilla also says so for a reactor on
            // automatic control that ran dry, so the designated hand goes anyway (to load fuel), and for intruders
            // while a security officer is aboard, so crew whose profile lists the fight join in.
            bool boarders = __instance is AIObjectiveFightIntruders { Targets: { Count: > 0 } } && __instance.IsAllowed && !__instance.Abandon;
            if (original <= 0f && !boarders && (hand != character || __instance.Abandon)) { return; }
            float priority = Config.PriorityFor(profile, entry);
            if (__instance is AIObjectiveRescueAll all)
            {
                var patients = all.Targets.Where(t => t != character).ToList();
                // Treatment is instant, so a revived crewmate is another pair of hands: the downed go before any
                // autonomous work (except fighting off boarders); other critical patients right after the first task.
                if (!WorldState.Boarded && patients.Any(t => t.IsIncapacitated))
                {
                    priority = Math.Max(priority, Math.Min(Config.TopPriority + 0.75f, AIObjectiveManager.LowestOrderPriority - 0.1f));
                }
                else if (patients.Any(IsUrgentPatient))
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step / 2f);
                }
                // Standing in for the medic: first aid comes right after the bot's first task.
                else if (patients.Count > 0 && character == WorldState.ActingMedic)
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step);
                }
                // Gunners at battle stations leave first aid to the crew kept back for it.
                if (Gunnery.HoldsPost(character) && Gunnery.Reserve > 0) { priority = Math.Min(priority, Gunnery.Settings.CombatPriority - 0.1f); }
            }
            else if (__instance is AIObjectiveFightIntruders defend)
            {
                if (RescueFight.Urgent(defend, character)) { priority = Math.Max(priority, Math.Min(Config.TopPriority + 0.75f, AIObjectiveManager.LowestOrderPriority - 0.1f)); }
            }
            else if (reactor != null)
            {
                if (hand != null)
                {
                    // One bot runs the reactor, the others keep working. Overheating beats everything autonomous
                    // (the fire it starts keeps coming back); no power comes right after the bot's first task.
                    priority = hand != character ? 0f
                        : need == DamageControl.ReactorNeed.Overheat ? Math.Min(Config.TopPriority + 0.5f, AIObjectiveManager.LowestOrderPriority - 0.1f)
                        : Math.Max(priority, Config.TopPriority - Config.Step / 3f);
                }
                // Running fine: leave it to the automatic control and get back to damage control.
                else if (need == DamageControl.ReactorNeed.None && DamageControl.Active) { priority = Math.Min(priority, Config.MinPriority); }
            }
            else if (DamageControl.Active)
            {
                if (CrisisDeferred.Contains(__instance.Identifier)) { priority = Math.Min(priority, Config.MinPriority); }
                // With the base sealed and power available, pumping out comes before repairs: drained rooms stop
                // corroding the electronics and the oxygen generators can catch up.
                else if (__instance is AIObjectivePumpWater && DamageControl.BaseSealed && DamageControl.FloodedRooms > 0 && DamageControl.HasPower)
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step / 2f);
                }
                // Once the base is sealed, restoring power and life support goes ahead of everything but the bot's first task.
                // While breaches elsewhere still let water in, only devices that are out (or nearly) and not under water do.
                // Without reactor power or battery reserve the reactor can't wait for that (one bot on it, the rest keep sealing).
                else if (__instance is AIObjectiveRepairItems repairs && (DamageControl.BaseSealed || DamageControl.ReactorUrgent) &&
                    repairs.Targets.Any(t => (DamageControl.BaseSealed ? DamageControl.NeedsRestoring(t) :
                            DamageControl.IsReactor(t) && !t.Repairables.Any(r => r.CurrentFixer != null && r.CurrentFixer != character)) &&
                        AIObjectiveRepairItems.GetTargetPriority(t, character, AIObjectiveRepairItems.RequiredSuccessFactor) > 0f))
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step * 2f / 3f);
                }
                // Water still coming in: sealing the hull goes ahead of the other repairs. Fixing the electronics first
                // only feeds the water more of them to corrode.
                else if (__instance is AIObjectiveFixLeaks && DamageControl.Breaches > 0)
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step);
                }
            }
            Set(__instance, ref __result, priority);
        }

        internal const float CriticalVitality = 50f;
        /// <summary>Vanilla's threshold for first aid the player asked for (rescue order); used for the player always.</summary>
        internal const float PlayerCareVitality = 90f;
        /// <summary>Vanilla's normal threshold: below it the player's injuries are real ones, treated like critical.</summary>
        internal const float PlayerUrgentVitality = 75f;

        /// <summary>A human not run by the AI: the player (or a crewmate whose AI is switched off).</summary>
        internal static bool IsPlayerPatient(Character c) => c != null && c.IsHuman && !c.IsDead && !c.IsBot;

        /// <summary>Cared for like the player (thresholds, nearest helper): players and escort-mission passengers.</summary>
        internal static bool IsVipPatient(Character c) => IsPlayerPatient(c) || Passengers.IsPassenger(c);

        internal static bool IsUrgentPatient(Character c)
        {
            if (c.IsIncapacitated || Husks.NeedsCure(c) || Triage.Urgent(c)) { return true; }
            float vitality = AIObjectiveRescueAll.GetVitalityFactor(c);
            return vitality < CriticalVitality || (IsVipPatient(c) && vitality < PlayerUrgentVitality);
        }

        /// <summary>Vanilla threshold, raised to <see cref="PlayerCareVitality"/> for the player (rescuer null = any managed bot).</summary>
        internal static float CareThreshold(AIObjectiveManager manager, Character rescuer, Character target)
        {
            float vanilla = AIObjectiveRescueAll.GetVitalityThreshold(manager, rescuer, target);
            if (rescuer == target || !IsVipPatient(target) || (rescuer != null && !Config.IsManagedBot(rescuer))) { return vanilla; }
            return Math.Max(vanilla, PlayerCareVitality);
        }
        private static readonly Identifier[] CrisisDeferred = { "loaditems".ToIdentifier(), "cleanupitems".ToIdentifier(), "refuelitems".ToIdentifier() };

        /// <summary>
        /// Hypoxia's identifier doubles as its affliction type, so vanilla counts every drug's oxygen penalty twice
        /// (morphine: -40 instead of -20 per point). A patient whose vitality is below zero stops breathing and sinks
        /// ever deeper into hypoxia, so with the doubled penalty a painkiller never becomes suitable again: bots only do
        /// CPR while the patient slowly dies, even with morphine in their pocket. For such patients the penalty counts
        /// once, like any other affliction, so bots use morphine to get the vitality back above zero (overdose
        /// penalties still apply, and the correction ends as soon as the patient is breathing again).
        /// Vanilla also does CPR instead of anything scoring below -oxygen × 100, so deep in hypoxia the rescuer never
        /// fetched liquid oxygenite; oxygen treatments are raised just above CPR then.
        /// </summary>
        public static void CriticalTreatmentPostfix(CharacterHealth __instance, Dictionary<Identifier, float> treatmentSuitability,
            Character user, Limb limb, bool ignoreHiddenAfflictions, float predictFutureDuration)
        {
            try
            {
                if (!Config.IsAuthority || ignoreHiddenAfflictions || treatmentSuitability.Count == 0) { return; }
                if (user == null || !Config.IsManagedBot(user)) { return; }
                var patient = __instance.Character;
                if (patient == null || patient.IsDead) { return; }
                OverdoseGuard(__instance, patient, treatmentSuitability, user);
                bool fainted = patient.Vitality < 0f, breathless = patient.Oxygen < 0f;
                if (!fainted && !breathless) { return; }
                var hypoxia = __instance.GetAffliction(AfflictionPrefab.OxygenLow.Identifier, allowLimbAfflictions: false);
                if (hypoxia == null) { return; }
                fainted &= hypoxia.Prefab.AfflictionType == hypoxia.Identifier;
                float strength = predictFutureDuration > 0f ? __instance.GetPredictedStrength(hypoxia, predictFutureDuration, limb) : hypoxia.Strength;
                if (strength <= 0f) { return; }
                foreach (var id in treatmentSuitability.Keys.ToList())
                {
                    if (!ItemPrefab.Prefabs.TryGet(id, out ItemPrefab item)) { continue; }
                    float effect = item.GetTreatmentSuitability(hypoxia.Identifier);
                    if (effect < 0f && fainted) { treatmentSuitability[id] -= effect * strength; }
                    else if (effect > 0f && breathless && treatmentSuitability[id] > 0f)
                    {
                        treatmentSuitability[id] = Math.Max(treatmentSuitability[id], -patient.Oxygen * 100f + 1f);
                    }
                }
            }
            catch (Exception e) { Log("GetSuitableTreatments", e); }
        }

        private static readonly Identifier OpiateOverdose = "opiateoverdose".ToIdentifier();
        private static readonly Identifier OpiateTag = "opiate".ToIdentifier();
        /// <summary>Overdose strength from which no more opiates are given.</summary>
        private const float OverdoseLimit = 25f;
        private static readonly Dictionary<Character, double> overdoseNoted = new Dictionary<Character, double>();

        /// <summary>
        /// Vanilla only takes a little off a painkiller's score per point of overdose (morphine: -20 against +40 for pain),
        /// so bots kept injecting morphine into a bleeding crewmate: a 19% overdose and 37% addiction were seen in one
        /// fight, on top of the wounds. From <see cref="OverdoseLimit"/> no opiate (tagged so, or anything that adds to an
        /// opiate overdose) counts as a treatment for that patient.
        /// </summary>
        private static void OverdoseGuard(CharacterHealth health, Character patient, Dictionary<Identifier, float> suitability, Character user)
        {
            var overdose = health.GetAffliction(OpiateOverdose, allowLimbAfflictions: false);
            if (overdose == null || overdose.Strength < OverdoseLimit) { return; }
            bool blocked = false;
            foreach (var id in suitability.Keys.ToList())
            {
                if (suitability[id] <= 0f || !ItemPrefab.Prefabs.TryGet(id, out ItemPrefab item)) { continue; }
                if (!item.Tags.Contains(OpiateTag) && item.GetTreatmentSuitability(OpiateOverdose) >= 0f) { continue; }
                suitability[id] = -1f;
                blocked = true;
            }
            if (!blocked) { return; }
            double now = Timing.TotalTime;
            if (overdoseNoted.TryGetValue(patient, out double last) && now - last < 120.0) { return; }
            if (overdoseNoted.Count > 64) { overdoseNoted.Clear(); }
            overdoseNoted[patient] = now;
            DebugConsole.NewMessage($"[CWP 用藥] {patient.Name} 鴉片類藥物中毒 {overdose.Strength:0}% → {user.Name} 不再給嗎啡等鴉片類止痛藥，改用其他藥", Color.Orange);
        }

        private static bool InHand(AIObjective objective, Character character) =>
            objective.SubObjectives.Any() ||
            (objective is AIObjectiveRepairItem repair && AIObjectiveRepairItem.IsRepairing(character, repair.Item));

        private static void Set(AIObjective objective, ref float result, float value)
        {
            objective.Priority = value;
            result = value;
        }

        /// <summary>Give up heading inside and fight after this long outside.</summary>
        private const double OutsideRetreatLimit = 30.0;
        private static readonly Dictionary<Character, (double Since, double Last)> outsideRetreat = new Dictionary<Character, (double, double)>();

        public static void Reset() => outsideRetreat.Clear();

        /// <summary>
        /// Outside the sub vanilla fights a monster until one of them dies (its retreat only steers away from it, and
        /// find safety stands down while any fight is on). A managed bot outside without a go-to/follow order or a
        /// rescue drops the fight so find safety takes it back in; once inside, vanilla abandons fights with enemies
        /// outside. If it hasn't made it after <see cref="OutsideRetreatLimit"/> seconds it fights again.
        /// </summary>
        private static bool RetreatInside(AIObjectiveCombat combat, AIObjectiveManager manager, Character character)
        {
            var enemy = combat.Enemy;
            if (character.CurrentHull != null)
            {
                outsideRetreat.Remove(character);
                return false;
            }
            if (enemy == null || enemy.IsHuman || enemy.CurrentHull != null || Submarine.MainSub == null) { return false; }
            if (manager.CurrentOrder is AIObjectiveGoTo || manager.HasActiveObjective<AIObjectiveRescue>() || Escort.IsOut(character)) { return false; }
            double now = Timing.TotalTime;
            // A new fight (not just the next priority check of this one) starts a new attempt.
            if (!outsideRetreat.TryGetValue(character, out var state) || now - state.Last > 10.0)
            {
                state.Since = now;
                DebugConsole.NewMessage($"[CWP] {character.Name}：在船外遭 {enemy.DisplayName} 攻擊 → 先回船內（不在水中纏鬥）", Color.LightBlue);
            }
            outsideRetreat[character] = (state.Since, now);
            bool retreat = now - state.Since < OutsideRetreatLimit;
            if (!retreat && state.Last - state.Since < OutsideRetreatLimit)
            {
                DebugConsole.NewMessage($"[CWP] {character.Name}：{OutsideRetreatLimit:0} 秒還回不了船內 → 就地應戰", Color.Orange);
            }
            return retreat;
        }

        public static bool IdleCleanupPrefix(AIObjectiveIdle __instance)
        {
            if (!Config.IsAuthority || !Config.IsManagedBot(__instance.character)) { return true; }
            return Config.GetProfile(__instance.character)?.IdleCleanup != false;
        }

        /// <summary>
        /// Vanilla never lets non-medics treat others autonomously, so a downed medic simply dies.
        /// With firstaid="true" they may treat crewmates no medic can take care of right now
        /// (no medic available, or the medics are busy with other patients / player orders / fetching gear).
        /// The player and urgent patients get whoever is nearest; a medic arriving takes over.
        /// With no medic available, the acting medic (<see cref="WorldState.ActingMedic"/>) treats like one.
        /// Anyone who may treat also goes after a downed crewmate in a flooded or airless room (diving gear is fetched
        /// on the way); fire and enemies still keep them out (enemies at a distance don't, for a player: <see cref="RearAid"/>).
        /// A critical bot treating itself (often with nothing at
        /// hand) still gets help, which vanilla refuses.
        /// </summary>
        public static void RescueValidTargetPostfix(Character target, HumanAIController humanAI, ref bool __result)
        {
            try
            {
                if (__result || !Config.IsAuthority || humanAI == null) { return; }
                var character = humanAI.Character;
                if (character == target || !Config.IsManagedBot(character)) { return; }
                // Badly hurt itself: its own care first, others are left to someone who isn't bleeding out.
                if (Casualty.IsWounded(character)) { return; }
                // A player behind the line: the enemies that made vanilla refuse keep their distance.
                bool rear = RearAid.Covers(character, target);
                bool ordered = humanAI.ObjectiveManager.HasOrder<AIObjectiveRescueAll>();
                if (ordered && !rear) { return; }
                // Vanilla never treats anyone who recently hurt the bot (memory fades ~1 point/s, so a grenade blocks it
                // for minutes). Friendly fire from a crewmate or the player is forgiven unless the bot is fighting them.
                bool friendlyFire = character.GetDamageDoneByAttacker(target) > 0;
                if (friendlyFire && !Forgives(humanAI, target)) { return; }
                bool downed = target.IsIncapacitated;
                bool critical = Triage.Critical(target);
                if (!character.IsMedic && !ordered)
                {
                    if (Config.GetProfile(character)?.FirstAid != true) { return; }
                    WorldState.Refresh();
                    // The acting medic treats like a medic; other helpers leave patients to it.
                    if (character != WorldState.ActingMedic &&
                        (WorldState.HasFreeMedicFor(target, character) ||
                        // Don't pile on: one helper per patient (stable tie-break by ID so two helpers don't both back off).
                        Character.CharacterList.Any(c => c != character && c != target && c.AIController is HumanAIController other &&
                            WorldState.RescueTarget(other) == target &&
                            (WorldState.IsCaregiver(c) ? WorldState.MedicFirst(c, target, character) : c.ID < character.ID))))
                    {
                        // Let go of the patient: vanilla makes the medic wait while someone else holds them.
                        if (character.SelectedCharacter == target) { character.DeselectCharacter(); }
                        return;
                    }
                }
                // Medics: vanilla's refusal stands for non-critical patients, unless it only came from forgiven friendly fire
                // or enemies kept at a distance.
                else if (!ordered && !critical && !friendlyFire && !rear) { return; }

                // Re-apply the remaining vanilla safety checks.
                var hull = target.CurrentHull;
                if (!ordered && hull != null && humanAI.UnsafeHulls.Contains(hull) && !(downed && hull.FireSources.Count == 0) &&
                    !(rear && RearAid.SafeButForEnemies(character, hull)))
                {
                    return;
                }
                if (character.Submarine != null)
                {
                    if (!character.Submarine.IsEntityFoundOnThisSub(target.CurrentHull, includingConnectedSubs: true, allowDifferentTeam: false, allowDifferentType: true)) { return; }
                }
                else if (target.Submarine != null) { return; }
                if (target.IsBot && HumanAIController.IsActive(target) && target.AIController is HumanAIController targetAI)
                {
                    var targetManager = targetAI.ObjectiveManager;
                    // Fighting (or backing off): vanilla waits until it's over, by then a bleeding bot is dead. Patched up
                    // anyway when badly hurt and the enemies keep their distance (rear aid), or no enemy is around at all.
                    bool busy = targetManager.HasActiveObjective<AIObjectiveCombat>() || targetManager.HasActiveObjective<AIObjectiveFindSafety>();
                    // With a fight on, rear aid alone decides (it also backs off when enemies come close or have the line).
                    if (busy && !rear && !(critical && !RearAid.InFight(character, target))) { return; }
                    if (targetManager.HasActiveObjective<AIObjectiveRescue>() && !critical) { return; }
                }
                if (!rear && target.CurrentHull != null &&
                    Character.CharacterList.Any(c => c.CurrentHull == target.CurrentHull && !HumanAIController.IsFriendly(character, c) && HumanAIController.IsActive(c)))
                {
                    return;
                }
                __result = true;
            }
            catch (Exception e) { Log("RescueAll.IsValidTargetForAI", e); }
        }

        internal static bool Forgives(HumanAIController ai, Character attacker) =>
            attacker.TeamID == ai.Character.TeamID &&
            !ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat combat && combat.Enemy == attacker);

        /// <summary>
        /// Vanilla ignores injuries above 75% vitality as minor (90% only when the player orders first aid), so a hurt
        /// player who doesn't order anything is left alone. Managed bots treat the player below <see cref="PlayerCareVitality"/>,
        /// and anyone with a husk infection while calyxanide is aboard (the parasite barely touches vitality until it's too late).
        /// Runs after every vanilla check passed (the minor-injury flag is only set at the very end).
        /// </summary>
        public static void RescueTargetPostfix(Character target, Character character, ref bool ignoredAsMinorWounds, bool onlyTreatAutomaticallyIfMedicOrOrdered, ref bool __result)
        {
            try
            {
                if (!Config.IsAuthority || character == null) { return; }
                // Escort-mission passengers are on another team: vanilla refuses them before looking at their wounds.
                if (!__result && character != target && Passengers.IsPassenger(target) && Config.IsManagedBot(character) && character.AIController is HumanAIController passengerAI)
                {
                    if (Passengers.Treatable(target, character, passengerAI, onlyTreatAutomaticallyIfMedicOrOrdered, out bool minor))
                    {
                        ignoredAsMinorWounds = false;
                        __result = true;
                        return;
                    }
                    ignoredAsMinorWounds = minor;
                }
                if (__result || !ignoredAsMinorWounds) { return; }
                if (!Config.IsManagedBot(character)) { return; }
                if (Husks.NeedsCure(target))
                {
                    ignoredAsMinorWounds = false;
                    __result = true;
                    return;
                }
                // Looks fine now, passes out within a minute: not a minor wound.
                bool fading = Triage.Urgent(target);
                if (character == target || (!IsVipPatient(target) && !fading)) { return; }
                if (!fading && AIObjectiveRescueAll.GetVitalityFactor(target) >= CareThreshold(null, character, target)) { return; }
                if (!AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any()) { return; }
                ignoredAsMinorWounds = false;
                __result = true;
            }
            catch (Exception e) { Log("RescueAll.IsValidTarget", e); }
        }

        /// <summary>
        /// Vanilla calls a treatment done once the patient is above 75%; for the player, managed bots keep going up to
        /// <see cref="PlayerCareVitality"/> (otherwise they walk over, declare the player healed and leave).
        /// </summary>
        public static bool RescueDonePrefix(AIObjectiveRescue __instance, ref bool __result)
        {
            try
            {
                if (!Config.IsAuthority) { return true; }
                var target = __instance.Target;
                var character = __instance.character;
                if (target == null || target.Removed || !Config.IsManagedBot(character)) { return true; }
                // Infected: not done until the parasite is gone (vanilla stops once vitality looks fine).
                if (Husks.NeedsCure(target))
                {
                    __result = false;
                    return false;
                }
                // Above 75 % but still bleeding out: not done yet.
                bool fading = Triage.Urgent(target);
                if (!fading && (target == character || !IsVipPatient(target))) { return true; }
                if (!fading && AIObjectiveRescueAll.GetVitalityFactor(target) >= CareThreshold(__instance.objectiveManager, character, target)) { return true; }
                if (!AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any()) { return true; }
                __result = false;
                return false;
            }
            catch (Exception e)
            {
                Log("Rescue.CheckObjectiveState", e);
                return true;
            }
        }

        /// <summary>
        /// Vanilla: while any medic is conscious, non-medics don't even treat themselves.
        /// With firstaid="true" they compute the normal priority instead.
        /// </summary>
        public static void RescueAllTargetPriorityPostfix(AIObjectiveRescueAll __instance, ref float __result)
        {
            try
            {
                if (__result < 100f || !Config.IsAuthority) { return; }
                var character = __instance.character;
                if (character == null || character.IsMedic || !Config.IsManagedBot(character)) { return; }
                if (__instance.objectiveManager.IsOrder(__instance)) { return; }
                if (Config.GetProfile(character)?.FirstAid != true) { return; }
                var targets = __instance.Targets;
                if (targets.Count == 0) { return; }
                float worst = targets.Min(t => AIObjectiveRescueAll.GetVitalityFactor(t));
                if (targets.Contains(character))
                {
                    if (character.Bleeding > 10) { worst = 0; }
                    worst /= 2;
                }
                __result = worst;
            }
            catch (Exception e) { Log("RescueAll.GetTargetPriority", e); }
        }

        /// <summary>Rescue priorities of someone dying within the forecast, and of someone passing out soon (vanilla's go up to 90).</summary>
        private const float DyingPriority = 86f;
        private const float FadingPriority = 80f;

        /// <summary>Patients by the time they have left; selfcare="X": below X% vitality the bot treats itself before anyone else.</summary>
        public static void RescuePriorityPostfix(AIObjectiveRescue __instance, ref float __result)
        {
            try
            {
                if (!Config.IsAuthority || __instance.Abandon) { return; }
                var character = __instance.character;
                if (!Config.IsManagedBot(character) || __instance.Target == null) { return; }
                if (__instance.Target != character)
                {
                    // Whoever dies first goes first: vanilla only looks at the wounds now (down but stable beats bleeding out).
                    if (__result <= 0f || !Triage.Settings.Enabled) { return; }
                    double left = Triage.Of(__instance.Target).Death;
                    float near = 1f - MathHelper.Clamp(Vector2.Distance(character.WorldPosition, __instance.Target.WorldPosition) / 5000f, 0f, 1f);
                    float ranked = left < Triage.Settings.Horizon ? DyingPriority + 2f * (1f - (float)left / Triage.Settings.Horizon) + near
                        : Triage.Urgent(__instance.Target) ? Math.Max(__result, FadingPriority + near) : Math.Min(__result, DyingPriority - 1f);
                    __instance.Priority = ranked;
                    __result = ranked;
                    return;
                }
                float threshold = Config.GetProfile(character)?.SelfCare ?? 0f;
                if (threshold <= 0f || AIObjectiveRescueAll.GetVitalityFactor(character) >= threshold) { return; }
                float boosted = AIObjectiveManager.EmergencyObjectivePriority - 1;
                if (__result < boosted)
                {
                    __instance.Priority = boosted;
                    __result = boosted;
                }
            }
            catch (Exception e) { Log("Rescue.GetPriority", e); }
        }
    }
}
