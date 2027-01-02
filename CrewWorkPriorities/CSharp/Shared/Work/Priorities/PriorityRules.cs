using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>How important each of a bot's objectives is: the profile's order, damage control, emergencies.</summary>
    internal static partial class PriorityRules
    {
        internal static Module Register() => new Module("核心優先度")
        {
            Tick = ShortenFriendlyRetreat,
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
                Log.Line($"[CWP] {character.Name}：被 {enemy.Name} 誤傷，躲開 {FriendlyRetreatTime:0} 秒後回去工作（原版 10 秒）", Color.LightBlue);
            }
        }

        public static void CalculatePriorityPostfix(AIObjective __instance, ref float __result)
        {
            if (!Config.Enabled || !Config.IsAuthority) { return; }
            long started = Perf.Begin();
            // Suppress only the threatened controls, even for a persistent gun order. Neither a lease nor a
            // fixed band may restore that operate objective until the local danger has cleared.
            if (__instance is AIObjectiveOperateItem && Gunnery.PausesGun(__instance))
            {
                Set(__instance, ref __result, 0f);
                Perf.End(Perf.Priorities, started);
                return;
            }
            float vanilla = __result;
            Rank(__instance, ref __result);
            // 2.23.0 K4: a resident's chore ranks above idling and tidying, below everything else of its own (StationHands).
            if (StationHands.Rank(__instance, out float chore)) { Set(__instance, ref __result, chore); }
            // 2.22.1 (<HomeFixes loop>): at home, vanilla's cleanup doesn't pre-empt a bot's Deliver or Restock job (HomeLoop.CleanupCap; NaN: no cap).
            float homeCap = HomeLoop.CleanupCap(__instance);
            if (__result > homeCap) { Set(__instance, ref __result, homeCap); }
            // 2.21.0: the work board's leases adjust what the rules above gave (Board/Execution/Executor: never a value of 60 or
            // more, never one the rules set to 0, a parked lease's objective waits); it catches its own errors (fail-open).
            if (Executor.Adjust(__instance, __instance.character, __instance.objectiveManager, vanilla, __result, out float leased))
            {
                Set(__instance, ref __result, leased);
            }
            // 2.22.2 (K4, SPEC M5): an un-leased actuator run (the overhaul, a skill take-over) ranks at its owner's fixed value.
            else if (Actuator.FixedPriority(__instance, vanilla, out float run)) { Set(__instance, ref __result, run); }
            Perf.End(Perf.Priorities, started);
        }

        private static void Rank(AIObjective __instance, ref float __result)
        {
            var manager = __instance.objectiveManager;
            var character = __instance.character;
            if (manager == null || !Config.IsManagedBot(character)) { return; }
            if (__instance is AIObjectiveFixLeak || __instance is AIObjectiveRepairItem) { return; }
            if (manager.IsOrder(__instance) || !manager.Objectives.Contains(__instance)) { return; }
            // Sent out as reinforcement (Escort.Reinforce): it carries the escort order's name but is no profile task.
            if (__instance is AIObjectiveEscort { Auto: true }) { return; }
            // Badly hurt: what can wait drops below going to the medic (Casualty).
            if (__result > Casualty.DeferredPriority && Casualty.Defers(character, __instance))
            {
                Set(__instance, ref __result, Casualty.DeferredPriority);
                return;
            }

            float original = __result;
            if (__instance is AIObjectiveCombat combat)
            {
                // Pulling its downed charge out from among hostiles (an escort, 2.20.2): the fight would hold it there.
                if (original > 0f && Escort.IsEvacuating(character)) { Set(__instance, ref __result, 0f); }
                else if (original > 0f && RetreatInside(combat, manager, character)) { Set(__instance, ref __result, 0f); }
                else if (original > 0f && combat.Mode is AIObjectiveCombat.CombatMode.Defensive or AIObjectiveCombat.CombatMode.Retreat &&
                    RearAid.Holds(manager, character))
                {
                    Set(__instance, ref __result, 0f);
                }
                return;
            }
            if (__instance is AIObjectiveFindSafety)
            {
                // Being taken out of the flames by CWP (AIObjectiveLeaveFire) or out of a reactor's blast (Meltdown), or the
                // reactor's hand on its way to touch the controls in them or running them in its burning room: vanilla's escape
                // would steer from the fire's left edge only or fetch diving gear first, and leave the bot in the flames (or
                // take the hand away; stop in the first safe room inside the blast). Not when
                // drowning, nor short of air once out of the flames while CWP isn't taking it where it can breathe: then
                // vanilla fetches a mask (2.18.0 review: waiting at the spot, it passed out).
                if (original > 0f && (FireSafety.Guiding(character) || FireSafety.ReactorTrip(character) || Meltdown.Guiding(character)) &&
                    !FireSafety.AirFirst(FireSafety.ShortOfAir(character), character.AnimController.HeadInWater, FireSafety.Exposed(character), FireSafety.GuidingToAir(character)))
                {
                    Set(__instance, ref __result, 0f);
                    return;
                }
                // Out in the water on a rescue, suited: the way in is with the patient, not alone. The same for whoever
                // welds a breach from outside (WeldReach), until it turns back.
                if (original > 0f && (OutsideRescue.KeepsOut(character) || WeldReach.KeepsOut(character)))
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
                // Water coming in: the suit run (a suit reached in time, or a room that stays survivable to wait in) holds
                // vanilla's finding safety, which for the crew inside the sub only fetches diving gear with no regard for
                // pressure (live run 128: three bots walked into crushing rooms), until short of air, fire or an order.
                // A bot the run doesn't decide for (a mask the ration sent it for, nothing planned): on CWP's diving gear
                // trip, fleeing a wet (not yet deadly) room only to come back for the gear seconds later loses the race
                // with the water; vanilla takes over once the pressure is lethal (review: per bot, not per setting).
                if (original > Executor.Trips.DivePriority && character.CurrentHull is Hull hull)
                {
                    bool owned = SuitRun.Owns(character);
                    if (SuitRun.HoldsSafety(owned, owned && SuitRun.HoldsFindSafety(manager, character), DivingGear.FetchingDivingGear(manager, character),
                        character.IsLowInOxygen, hull.LethalPressure > 0f, hull.FireSources.Count > 0))
                    {
                        Set(__instance, ref __result, (owned ? SuitRun.RunPriority(character) : Executor.Trips.DivePriority) - 0.1f);
                    }
                }
                return;
            }
            if (original >= AIObjectiveManager.EmergencyObjectivePriority) { return; }
            // 2.20.7: a medic saving an urgent patient (crew, passenger, dweller) isn't pulled to a gun, unless under attack with
            // nobody else to man one (MedicDuty.KeptFromGuns): in play the medic went back to the turret 27 times while a
            // passenger in cardiac trouble waited.
            if (original > 0f && MedicDuty.IsGunJob(__instance) && MedicDuty.KeptFromGuns(character, out _))
            {
                Set(__instance, ref __result, Math.Min(original, Config.MinPriority));
                return;
            }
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

            if (Executor.Trips.TryGet(__instance, out var managed))
            {
                float gear = Executor.Trips.PriorityFor(managed);
                // Medicine is never deferred: a bandage or morphine at hand buys time for the next casualty.
                // Fuel rods too, except for the bot given the power job (Dispatch): the reactor gets one pair of hands.
                if (DamageControl.Active && !managed.Medical && (managed.Kind is GearKind.Carry or GearKind.Wear or GearKind.Return or GearKind.Stow or GearKind.Stock ||
                    (managed.Kind == GearKind.Fuel && Dispatch.DefersFuel(character)))) { gear = Math.Min(gear, Config.MinPriority); }
                // Otherwise the bot flip-flops between the cabinet and the repairs and never gets there.
                else if (DamageControl.Active && managed.Medical && manager.CurrentObjective == __instance) { gear = Math.Max(gear, Executor.Trips.MedicalTripPriority); }
                // The suit trip while the bot's own room is about to crush it: above orders and the way out of the flames (SuitRun).
                if (managed.Kind == GearKind.Dive && gear > 0f && SuitRun.Urgent(character)) { gear = Math.Max(gear, SuitRun.RunPriority(character)); }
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
            // 2.22.2 (K4, SPEC §2.7): CWP's own objective (actuated, a trip, a CWP type) is no profile task, even labelled with an order's identifier.
            if (Executor.CwpOwned(__instance)) { CountSkip(__instance); return; }
            // FindSafety, Idle, Combat etc. keep vanilla behaviour.
            if (!OrderPrefab.Prefabs.ContainsKey(__instance.Identifier)) { return; }
            var profile = Config.GetProfile(character);
            if (profile == null) { return; }
            if (__instance is AIObjectiveRescueAll rescue && rescue.Targets.Contains(character))
            {
                // Burns from the fire being fought wait until it's out, unless they get serious or someone is down
                // (and, with fire safety, only out of the flames and well enough).
                if (FireFighting.Burning && original > FireFighting.Priority && FireFighting.IsAssigned(character) && FireSafety.BurnsCanWait(character) &&
                    AIObjectiveRescueAll.GetVitalityFactor(character) >= Math.Max(Patients.CriticalVitality, profile.SelfCare ?? 0f) &&
                    !AnyOther(rescue.Targets, character, PatientTest.Down))
                {
                    Set(__instance, ref __result, FireFighting.Priority - 0.1f);
                    return;
                }
                // Its own wounds that aren't urgent wait for the diving suit while its room floods, and during damage control
                // for its duty and the fire team (SelfCare; live run 127). Not while someone else on the list is urgent.
                if (original > 0f && !AnyOther(rescue.Targets, character, PatientTest.Urgent) &&
                    SelfCare.Ceiling(character, manager, profile.SelfCare, original) is float ceiling && original > ceiling)
                {
                    Set(__instance, ref __result, ceiling);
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
            // 2.23.0: nobody tidies while our station is under attack or being cleared; 2.26.0: nor while the crew's own chores wait.
            if (__instance is AIObjectiveCleanupItems && (StationAlarm.At(character.Submarine) || FloorSweep.VanillaPaused)) { Set(__instance, ref __result, 0f); return; }
            var reactor = (__instance as AIObjectiveOperateItem)?.Component as Reactor;
            var need = reactor == null ? DamageControl.ReactorNeed.None : DamageControl.Need(reactor.Item);
            var hand = need == DamageControl.ReactorNeed.None ? null : DamageControl.ReactorHand(reactor.Item);
            // Nothing to do for this task right now -> let the next one run. Vanilla also says so for a reactor on
            // automatic control that ran dry, so the designated hand goes anyway (to load fuel), and for intruders
            // while a security officer is aboard, so crew whose profile lists the fight join in.
            bool boarders = __instance is AIObjectiveFightIntruders { Targets: { Count: > 0 } } && __instance.IsAllowed && !__instance.Abandon;
            if (original <= 0f && !boarders && (hand != character || __instance.Abandon || !FireSafety.HandMayOverride(character, reactor, need == DamageControl.ReactorNeed.Overheat))) { return; }
            float priority = Config.PriorityFor(profile, entry);
            if (__instance is AIObjectiveRescueAll all)
            {
                // 2.22.2 (K4, R19): no allocation per sort (a reused list; BloodBank only reads it).
                var patients = Others(all.Targets, character);
                // Treatment is instant, so a revived crewmate is another pair of hands: the downed go before any
                // autonomous work (except fighting off boarders); other critical patients right after the first task.
                // Someone paused in a stasis bag is down but can't be helped until it comes off; nor someone down in the
                // flames: the fire team puts the fire around them out first (FireSafety).
                if (!WorldState.Boarded && AnyOther(all.Targets, character, PatientTest.DownReachable))
                {
                    priority = Math.Max(priority, Math.Min(Config.TopPriority + 0.75f, AIObjectiveManager.LowestOrderPriority - 0.1f));
                }
                else if (AnyOther(all.Targets, character, PatientTest.Urgent))
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step / 2f);
                }
                // A caregiver with a serious patient (Neurotrauma's signs, at any vitality) or an urgent one: above battle
                // stations, stowing, crafting and restocking, below the downed, orders and escaping (FirstAidRules).
                bool seriousCare = WorldState.IsCaregiver(character) && AnyOther(all.Targets, character, PatientTest.Serious);
                if (seriousCare) { priority = Math.Max(priority, FirstAidRules.SeriousCarePriority); }
                // Standing in for the medic: first aid comes right after the bot's first task.
                else if (patients.Count > 0 && character == WorldState.ActingMedic)
                {
                    priority = Math.Max(priority, Config.TopPriority - Config.Step);
                }
                // Getting blood for a patient (BloodBank's emergency draw or test, at the top of automatic work) with nothing
                // to give them meanwhile and nobody else worse off: the blood first, else the medic stood by them for 150 s.
                if (BloodBank.HoldsFirstAid(character, patients)) { priority = Math.Min(priority, BloodBank.EmergencyPriority - 0.5f); }
                // Gunners at battle stations leave first aid to the crew kept back for it.
                // A parked post still caps it (2.21.1 review: the cap gone at the park let the rescue outrank the post for good).
                if (Gunnery.HoldsPostAny(character) && Gunnery.Reserve > 0 && !seriousCare) { priority = Math.Min(priority, Gunnery.Settings.CombatPriority - 0.1f); }
            }
            else if (__instance is AIObjectiveFightIntruders defend)
            {
                // A crewmate down by the intruder, or this bot is the armed one that clears a breached room before anyone seals it (SealGuard).
                if (RescueFight.Urgent(defend, character) || SealGuard.Clears(character)) { priority = Math.Max(priority, Math.Min(Config.TopPriority + 0.75f, AIObjectiveManager.LowestOrderPriority - 0.1f)); }
                // 2.23.0 (<HomeFixes stationdefence>): else, in our station, a fight may wait a moment for the others (StationDefence).
                else if (StationDefence.HoldsBack(defend, character)) { Set(__instance, ref __result, 0f); return; }
            }
            else if (reactor != null)
            {
                // 2.22.8 K3 (<BoardFixes reactorowner>, D-8.31): one owner per reactor; while the owner claims the controls
                // another bot's autonomous operate on it is 0 (orders never reach this branch); a reactor the owner doesn't watch
                // or claim stays vanilla's; with the switch off MayOperate is always true (2.22.7's hand rule below).
                if (!ReactorOwner.MayOperate(character, reactor.Item))
                {
                    ReactorOwner.NoteNonOwnerZero(character);
                    Set(__instance, ref __result, 0f);
                    return;
                }
                if (hand != null)
                {
                    // One bot runs the reactor, the others keep working. Overheating beats everything autonomous
                    // (the fire it starts keeps coming back); no power comes right after the bot's first task.
                    priority = hand != character ? 0f
                        : need == DamageControl.ReactorNeed.Overheat ? FireSafety.OverheatPriority(character, reactor, Math.Min(Config.TopPriority + 0.5f, AIObjectiveManager.LowestOrderPriority - 0.1f))
                        : Dispatch.NoPowerPriority(character, reactor.Item, Math.Max(priority, Config.TopPriority - Config.Step / 3f));
                    // At controls clear of the flames in a burning room: vanilla's finding safety waits (FireSafety.ReactorTrip).
                    if (hand == character && priority > 0f) { FireSafety.RunsReactor(character, reactor); }
                }
                // Running fine: leave it to the automatic control and get back to damage control.
                else if (need == DamageControl.ReactorNeed.None && DamageControl.Active) { priority = Math.Min(priority, Config.MinPriority); }
            }
            // Damage control: the job each bot was given by the clocks (Dispatch); 2.17.1's base-first order was deleted (2.22.4, D1).
            else if (DamageControl.Active) { priority = Dispatch.Rank(__instance, character, priority); }
            // Damage control over with a breach into a dry room still open: sealing stays ahead of routine repairs (live run 128).
            else if (DamageControl.SealTail) { priority = Dispatch.TailRank(__instance, priority); }
            Set(__instance, ref __result, priority);
        }

        internal static void Set(AIObjective objective, ref float result, float value)
        {
            objective.Priority = value;
            result = value;
        }

        /// <summary>Give up heading inside and fight after this long outside.</summary>
        private const double OutsideRetreatLimit = 30.0;
        private static Dictionary<Character, (double Since, double Last)> outsideRetreat => Mine.outsideRetreat;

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
            double now = GameClock.Now;
            // A new fight (not just the next priority check of this one) starts a new attempt.
            if (!outsideRetreat.TryGetValue(character, out var state) || now - state.Last > 10.0)
            {
                state.Since = now;
                Log.Line($"[CWP] {character.Name}：在船外遭 {enemy.DisplayName} 攻擊 → 先回船內（不在水中纏鬥）", Color.LightBlue);
            }
            outsideRetreat[character] = (state.Since, now);
            bool retreat = now - state.Since < OutsideRetreatLimit;
            if (!retreat && state.Last - state.Since < OutsideRetreatLimit)
            {
                Log.Line($"[CWP] {character.Name}：{OutsideRetreatLimit:0} 秒還回不了船內 → 就地應戰", Color.Orange);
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
