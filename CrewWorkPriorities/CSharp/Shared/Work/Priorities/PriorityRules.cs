using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How important each of a bot's objectives is: the profile's order, damage control, emergencies.</summary>
    internal static class PriorityRules
    {
        internal static Module Register() => new Module("核心優先度")
        {
            Tick = ShortenFriendlyRetreat,
            Reset = Reset,
            Patches = p =>
            {
                p.Patch(typeof(AIObjective), nameof(AIObjective.CalculatePriority), typeof(PriorityRules), postfix: nameof(CalculatePriorityPostfix));
                p.Patch(typeof(AIObjectiveManager), nameof(AIObjectiveManager.CreateAutonomousObjectives), typeof(PriorityRules), postfix: nameof(CreateAutonomousObjectivesPostfix));
                p.Patch(typeof(AIObjectiveIdle), "CleanupItems", typeof(PriorityRules), prefix: nameof(IdleCleanupPrefix));
            }
        };

        public static void CreateAutonomousObjectivesPostfix(AIObjectiveManager __instance, Character ___character)
        {
            try
            {
                if (!Config.IsAuthority || !Config.IsManagedBot(___character) || Config.GetProfile(___character) == null) { return; }
                TaskSpawner.PurgeVanillaDelayed(__instance);
                TaskSpawner.EnsureTasks(__instance, ___character, force: true);
            }
            catch (Exception e) { ModLog.Error("CreateAutonomousObjectives", e); }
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
                    AIObjectiveRescueAll.GetVitalityFactor(character) >= Math.Max(Patients.CriticalVitality, profile.SelfCare ?? 0f) &&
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
                else if (patients.Any(Patients.IsUrgentPatient))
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
        private static readonly Identifier[] CrisisDeferred = { "loaditems".ToIdentifier(), "cleanupitems".ToIdentifier(), "refuelitems".ToIdentifier() };

        internal static void Set(AIObjective objective, ref float result, float value)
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
    }
}
