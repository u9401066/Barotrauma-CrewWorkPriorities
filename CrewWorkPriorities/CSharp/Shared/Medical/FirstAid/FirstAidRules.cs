using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>Vanilla's first aid, changed: who treats whom, who comes first, and which medicine is safe.</summary>
    internal static partial class FirstAidRules
    {
        internal static Module Register() => new Module("急救規則")
        {
            Patches = p =>
            {
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTargetForAI", typeof(FirstAidRules), postfix: nameof(RescueValidTargetPostfix));
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTarget", typeof(FirstAidRules), postfix: nameof(RescueTargetPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(bool).MakeByRefType(), typeof(bool) });
                p.Patch(typeof(AIObjectiveRescue), "CheckObjectiveState", typeof(FirstAidRules), prefix: nameof(RescueDonePrefix));
                p.Patch(typeof(AIObjectiveRescueAll), "GetTargetPriority", typeof(FirstAidRules), postfix: nameof(RescueAllTargetPriorityPostfix));
                p.Patch(typeof(AIObjectiveRescue), "GetPriority", typeof(FirstAidRules), postfix: nameof(RescuePriorityPostfix));
                p.Patch(typeof(CharacterHealth), nameof(CharacterHealth.GetSuitableTreatments), typeof(FirstAidRules), postfix: nameof(CriticalTreatmentPostfix));
            }
        };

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
                if (!Config.IsAuthority || ignoreHiddenAfflictions || user == null) { return; }
                if (!Config.IsManagedBot(user))
                {
                    // Another team's bot: CWP's entries are on every affliction's list, so their conditions hold for it too.
                    if (user.IsBot && __instance.Character is Character target && !target.IsDead) { MedicalKnowledge.Screen(__instance, treatmentSuitability, limb, user); }
                    return;
                }
                var patient = __instance.Character;
                if (patient == null || patient.IsDead) { return; }
                // What medical.xml and Neurotrauma know, and what mustn't be used here (before the empty check: it can add).
                MedicalKnowledge.Adjust(__instance, treatmentSuitability, limb, user);
                // A passenger: looked over and reported first, and the crew's last supplies kept while it isn't urgent.
                Passengers.Ration(patient, user, treatmentSuitability);
                // Vanilla now scores each item for the affliction it asked about (after the look-over, which asks again).
                MedicalKnowledge.Asked(user, __instance, limb);
                if (treatmentSuitability.Count == 0) { return; }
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
            catch (Exception e) { ModLog.Error("GetSuitableTreatments", e); }
        }

        /// <summary>
        /// Vanilla never lets non-medics treat others autonomously, so a downed medic simply dies.
        /// With firstaid="true" they may treat crewmates no medic can take care of right now
        /// (no medic available, or the medics are busy with other patients / player orders / fetching gear).
        /// The player and urgent patients get whoever is nearest; a medic arriving takes over.
        /// With no medic available, the acting medic (<see cref="WorldState.ActingMedic"/>) treats like one.
        /// Anyone who may treat also goes after a downed crewmate in a flooded or airless room (diving gear is fetched
        /// on the way); fire and enemies still keep them out (enemies at a distance don't, for a player: <see cref="RearAid"/>;
        /// nor flames next door reaching into the room while the patient is out of them: <see cref="FireSafety.SafeButForReach"/>).
        /// A critical bot treating itself (often with nothing at
        /// hand) still gets help, which vanilla refuses.
        /// </summary>
        public static void RescueValidTargetPostfix(Character target, HumanAIController humanAI, ref bool __result)
        {
            try
            {
                if (!Config.IsAuthority || humanAI == null) { return; }
                // Someone down in the flames is the fire team's first (FireSafety), for every managed bot, medics too.
                if (__result && FireSafety.BlocksRescue(humanAI.Character, target, humanAI.ObjectiveManager.HasOrder<AIObjectiveRescueAll>())) { __result = false; return; }
                if (__result) { return; }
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
                // The room counts as unsafe only for flames next door that reach into it, not where the patient is (FireSafety).
                bool reachOnly = !ordered && FireSafety.SafeButForReach(humanAI, target);
                if (!character.IsMedic && !ordered)
                {
                    if (Config.GetProfile(character)?.FirstAid != true) { return; }
                    WorldState.Refresh();
                    // The acting medic treats like a medic; other helpers leave patients to it. Not halfway to a treatment bed
                    // (Surgery): the patient would be dropped where they are (run 133: across the medbay hatch); the medic
                    // takes over by the bed.
                    if (character != WorldState.ActingMedic && !Surgery.Dragging(character, target) &&
                        (MedicDuty.HasFreeMedicFor(target, character) ||
                        // Don't pile on: one helper per patient (stable tie-break by ID so two helpers don't both back off).
                        Character.CharacterList.Any(c => c != character && c != target && c.AIController is HumanAIController other &&
                            MedicDuty.RescueTarget(other) == target &&
                            (WorldState.IsCaregiver(c) ? MedicDuty.MedicFirst(c, target, character) : c.ID < character.ID))))
                    {
                        // Let go of the patient: vanilla makes the medic wait while someone else holds them.
                        if (character.SelectedCharacter == target) { character.DeselectCharacter(); }
                        return;
                    }
                }
                // Medics: vanilla's refusal stands for non-critical patients, unless it only came from forgiven friendly fire,
                // enemies kept at a distance or flames next door.
                else if (!ordered && !critical && !friendlyFire && !rear && !reachOnly) { return; }

                // Re-apply the remaining vanilla safety checks.
                var hull = target.CurrentHull;
                if (!ordered && hull != null && humanAI.UnsafeHulls.Contains(hull) && !(downed && (FireSafety.On ? !FireSafety.Exposed(target) : hull.FireSources.Count == 0)) &&
                    !(rear && RearAid.SafeButForEnemies(character, hull)) && !reachOnly)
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
            catch (Exception e) { ModLog.Error("RescueAll.IsValidTargetForAI", e); }
        }

        internal static bool Forgives(HumanAIController ai, Character attacker) =>
            attacker.TeamID == ai.Character.TeamID &&
            !ai.ObjectiveManager.Objectives.Any(o => o is AIObjectiveCombat combat && combat.Enemy == attacker);

        /// <summary>
        /// Vanilla ignores injuries above 75% vitality as minor (90% only when the player orders first aid), so a hurt
        /// player who doesn't order anything is left alone. Managed bots treat the player below <see cref="Patients.PlayerCareVitality"/>,
        /// and anyone with a husk infection while calyxanide is aboard (the parasite barely touches vitality until it's too late).
        /// Runs after every vanilla check passed (the minor-injury flag is only set at the very end). Nobody takes on
        /// someone paused in a stasis bag (medical.xml &lt;Hold&gt;): vanilla still would (low vitality, cardiac arrest),
        /// then had nothing to give and either stood by them or, out of breath, did CPR for the whole stasis, which with
        /// Neurotrauma only hurts (blunt trauma, broken ribs).
        /// </summary>
        public static void RescueTargetPostfix(Character target, Character character, ref bool ignoredAsMinorWounds, bool onlyTreatAutomaticallyIfMedicOrOrdered, ref bool __result)
        {
            RescueTargetRules(target, character, ref ignoredAsMinorWounds, onlyTreatAutomaticallyIfMedicOrOrdered, ref __result);
            // Last: a managed bot only goes where it can give something (or do CPR), and not right after giving up there.
            try
            {
                if (__result && Config.IsAuthority && character != null && Config.IsManagedBot(character) && !RescueGate.Allow(character, target)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("RescueGate.Allow", e); }
        }

        private static void RescueTargetRules(Character target, Character character, ref bool ignoredAsMinorWounds, bool onlyTreatAutomaticallyIfMedicOrOrdered, ref bool __result)
        {
            try
            {
                if (!Config.IsAuthority || character == null) { return; }
                if (character != target && Config.Enabled && Config.IsManagedBot(character) && Triage.Held(target))
                {
                    __result = false;
                    ignoredAsMinorWounds = false;
                    return;
                }
                // A passenger is treated by one caretaker until it's urgent (Passengers.MayTreat), whichever rule lets it.
                bool passenger = character != target && Passengers.IsPassenger(target);
                // Escort-mission passengers are on another team: vanilla refuses them before looking at their wounds.
                if (!__result && character != target && Passengers.IsPassenger(target) && Config.IsManagedBot(character) && character.AIController is HumanAIController passengerAI)
                {
                    if (Passengers.Treatable(target, character, passengerAI, onlyTreatAutomaticallyIfMedicOrOrdered, out bool minor))
                    {
                        ignoredAsMinorWounds = false;
                        __result = true;
                        return;
                    }
                    // Neurotrauma's organ damage or blood loss at full vitality: the caretaker still looks (and reports) below.
                    ignoredAsMinorWounds = minor || MedicalKnowledge.NeedsCare(target);
                }
                if (__result || !ignoredAsMinorWounds) { return; }
                if (!Config.IsManagedBot(character)) { return; }
                if (Husks.NeedsCure(target))
                {
                    ignoredAsMinorWounds = false;
                    __result = !passenger || Passengers.MayTreat(character, target);
                    return;
                }
                // Down and better off by a treatment bed (Surgery): a rescue target, so the medic comes and drags them there.
                if (Surgery.WantsBed(target, character))
                {
                    ignoredAsMinorWounds = false;
                    __result = !passenger || Passengers.MayTreat(character, target);
                    return;
                }
                // Neurotrauma's wounds (an arterial cut, blood loss) take no vitality: what a known treatment covers isn't minor.
                if (MedicalKnowledge.NeedsCare(target))
                {
                    ignoredAsMinorWounds = false;
                    __result = !passenger || Passengers.MayTreat(character, target);
                    return;
                }
                // Looks fine now, passes out within a minute: not a minor wound.
                bool fading = Triage.Urgent(target);
                if (character == target || (!Patients.IsVipPatient(target) && !fading)) { return; }
                if (!fading && AIObjectiveRescueAll.GetVitalityFactor(target) >= Patients.CareThreshold(null, character, target)) { return; }
                if (!AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any()) { return; }
                ignoredAsMinorWounds = false;
                __result = !passenger || Passengers.MayTreat(character, target);
            }
            catch (Exception e) { ModLog.Error("RescueAll.IsValidTarget", e); }
        }

        /// <summary>
        /// Vanilla calls a treatment done once the patient is above 75%; for the player, managed bots keep going up to
        /// <see cref="Patients.PlayerCareVitality"/> (otherwise they walk over, declare the player healed and leave).
        /// Someone put into a stasis bag meanwhile: done for now (see <see cref="RescueTargetPostfix"/>).
        /// </summary>
        public static bool RescueDonePrefix(AIObjectiveRescue __instance, ref bool __result)
        {
            try
            {
                if (!Config.IsAuthority) { return true; }
                var target = __instance.Target;
                var character = __instance.character;
                if (target == null || target.Removed || !Config.IsManagedBot(character)) { return true; }
                if (target != character && Config.Enabled && Triage.Held(target))
                {
                    __result = true;
                    return false;
                }
                // Still to be taken to a treatment bed (Surgery): not done before the drag starts.
                if (Surgery.HoldsRescue(__instance))
                {
                    __result = false;
                    return false;
                }
                // Infected: not done until the parasite is gone (vanilla stops once vitality looks fine).
                if (Husks.NeedsCure(target))
                {
                    __result = false;
                    return false;
                }
                // Vitality fine but still something a known treatment covers (Neurotrauma), with a treatment to give: not done.
                if (MedicalKnowledge.NeedsCare(target) && MedicalKnowledge.CanTreat(target, character))
                {
                    __result = false;
                    return false;
                }
                // Above 75 % but still bleeding out: not done yet.
                bool fading = Triage.Urgent(target);
                if (!fading && (target == character || !Patients.IsVipPatient(target))) { return true; }
                if (!fading && AIObjectiveRescueAll.GetVitalityFactor(target) >= Patients.CareThreshold(__instance.objectiveManager, character, target)) { return true; }
                if (!AIObjectiveRescueAll.GetTreatableAfflictions(target, ignoreTreatmentThreshold: false).Any()) { return true; }
                __result = false;
                return false;
            }
            catch (Exception e)
            {
                ModLog.Error("Rescue.CheckObjectiveState", e);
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
                if (!Config.IsAuthority) { return; }
                var character = __instance.character;
                if (character == null || !Config.IsManagedBot(character)) { return; }
                // Vanilla ranks first aid by the vitality missing: Neurotrauma's organ damage or a cut artery at full
                // vitality ranks 0 and nobody ever goes. A medic (or the crew's best without one awake) goes at a modest priority.
                if (__result > 100f - QuietCarePriority && __instance.Targets.Count > 0 && (character.IsMedic || !AnyMedicAwake(character)) &&
                    __instance.Targets.Any(t => t != character && MedicalKnowledge.NeedsCare(t)))
                {
                    __result = 100f - QuietCarePriority;
                    return;
                }
                if (__result < 100f || character.IsMedic) { return; }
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
            catch (Exception e) { ModLog.Error("RescueAll.GetTargetPriority", e); }
        }

        /// <summary>First aid for what takes no vitality (Neurotrauma): above tidying and clean-up, below guns and repairs.</summary>
        private const float QuietCarePriority = 45f;

        private static bool AnyMedicAwake(Character except) =>
            Character.CharacterList.Any(c => c != except && c.IsMedic && c.IsOnPlayerTeam && !c.IsDead && !c.IsIncapacitated);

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
                    // Getting blood for this very patient (BloodBank, an emergency): standing by them with nothing to give waits
                    // (the first aid as a whole waits too: BloodBank.HoldsFirstAid in PriorityRules).
                    if (BloodBank.WaitsForBlood(character, __instance.Target))
                    {
                        ranked = Math.Min(ranked, BloodBank.EmergencyPriority - 1f);
                    }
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
            catch (Exception e) { ModLog.Error("Rescue.GetPriority", e); }
        }
    }
}
