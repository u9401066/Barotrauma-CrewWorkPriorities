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
            // 2.20.7: the resuscitation watch, the mission brief and their settings (Resuscitation).
            Tick = (m, c) => Resuscitation.Update(),
            Reset = Resuscitation.Reset,
            Sections = new[] { Resuscitation.Section },
            Patches = p =>
            {
                // CPR whatever vanilla's oxygen says (Resuscitation.Cpr.cs): first of the patches on GiveTreatment.
                p.Patch(typeof(AIObjectiveRescue), "GiveTreatment", typeof(Resuscitation), prefix: nameof(Resuscitation.GiveTreatmentPrefix),
                    postfix: nameof(Resuscitation.GiveTreatmentPostfix), args: new[] { typeof(float) }, priority: Patcher.First);
                p.Patch(typeof(AIObjectiveRescue), nameof(AIObjectiveRescue.ApplyTreatment), typeof(Resuscitation), postfix: nameof(Resuscitation.ApplyTreatmentPostfix));
                p.Patch(typeof(AIObjectiveRescue), nameof(AIObjectiveRescue.OnAbandon), typeof(Resuscitation), postfix: nameof(Resuscitation.RescueAbandonPostfix));
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTargetForAI", typeof(FirstAidRules), postfix: nameof(RescueValidTargetPostfix));
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTarget", typeof(FirstAidRules), postfix: nameof(RescueTargetPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(bool).MakeByRefType(), typeof(bool) });
                p.Patch(typeof(AIObjectiveRescue), "CheckObjectiveState", typeof(FirstAidRules), prefix: nameof(RescueDonePrefix));
                // A downed patient in a player's hands is still treated (FirstAidRules.Held.cs). First of the prefixes on Act.
                p.Patch(typeof(AIObjectiveRescue), "Act", typeof(FirstAidRules), prefix: nameof(RescueHeldPrefix), postfix: nameof(RescueHeldPostfix),
                    args: new[] { typeof(float) }, priority: Patcher.First);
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
            // 2.22.2 (K1, SPEC §3.1 M2): one call in 16 timed (cwp_perf "選藥（補丁，抽樣）"; a timing line only).
            long sampled = Perf.SampleBegin(TreatmentsSlot);
            try
            {
                if (!Config.IsAuthority) { return; }
                // Banned items (medical.xml <Ban>, 2.20.5): no bot, ours or another team's, gives one; a player's health screen is left alone.
                if (user?.IsBot == true) { ItemBans.Drop(treatmentSuitability); }
                // Items used by their derived effects (2.20.5) are for CWP's own bots: anyone else's list never has them,
                // and nobody's has one switched off since vanilla built its lists.
                MedicalKnowledge.DropDerived(treatmentSuitability, managed: user != null && Config.IsManagedBot(user));
                if (ignoreHiddenAfflictions || user == null) { return; }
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
                // A dweller the crew only gets air to (dwellers="air"): no medicine of the crew's or the station's on them, unless
                // their life is at stake (2.20.7, Patients.AirLife: then nothing life-saving is taken from the list).
                if (Passengers.AirOnly(patient) && !Passengers.TreatedNow(patient))
                {
                    treatmentSuitability.Clear();
                    return;
                }
                // A passenger: looked over and reported first, and the crew's last supplies kept while it isn't urgent
                // (Patients.IsUrgent, the answer the rescue gate and the retry use too: nothing is taken from someone the gate
                // sent a rescuer to because they need no item).
                Passengers.Ration(patient, user, treatmentSuitability);
                // The crew's last doses: kept for whoever is in danger (Watch.Reserve.cs).
                Watch.Reserve(patient, user, __instance, limb, treatmentSuitability);
                // Vanilla now scores each item for the affliction it asked about (after the look-over, which asks again).
                MedicalKnowledge.Asked(user, __instance, limb);
                if (treatmentSuitability.Count == 0) { return; }
                OverdoseGuard(__instance, patient, treatmentSuitability, user);
                // In arrest the life-savers first, fetched when not carried (2.20.7, Resuscitation.LifeFirst.cs).
                Resuscitation.LifeFirst(patient, user, treatmentSuitability);
                if (treatmentSuitability.Count == 0) { return; }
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
            finally { Perf.SampleEnd(TreatmentsSlot, sampled); }
        }

        /// <summary>The sampled timing of <see cref="CriticalTreatmentPostfix"/> (2.22.2, SPEC §3.1 M2).</summary>
        private static readonly Perf.Slot TreatmentsSlot = Perf.Sampled("選藥（補丁，抽樣）");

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
                // Neurotrauma's signs (organ failure, an infection, an arrest) at any vitality: as a critical patient here.
                bool serious = Triage.Serious(target);
                // The room counts as unsafe only for flames next door that reach into it, not where the patient is (FireSafety).
                bool reachOnly = !ordered && FireSafety.SafeButForReach(humanAI, target);
                // 2.21.0: the Treat lease's holder (work board on) goes whatever the profile and the pile-on rule say (Patients.Treat).
                bool leased = Patients.LeasedTo(character, target);
                if (!character.IsMedic && !ordered)
                {
                    if (!leased && Config.GetProfile(character)?.FirstAid != true) { return; }
                    WorldState.Refresh();
                    // The acting medic treats like a medic; other helpers leave patients to it. Not halfway to a treatment bed
                    // (Surgery): the patient would be dropped where they are (run 133: across the medbay hatch); the medic
                    // takes over by the bed.
                    if (!leased && character != WorldState.ActingMedic && !Surgery.Dragging(character, target) &&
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
                // enemies kept at a distance, flames next door, or the patient's own flight or self-care (NeurotraumaCare).
                else if (!ordered && !critical && !serious && !friendlyFire && !rear && !reachOnly) { return; }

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
                    // Fleeing only for its own breath (Neurotrauma's hypoxia or arrest in a room that is fine) isn't fleeing:
                    // vanilla's find safety took off the man's suit and kept the medic away while he suffocated (play 14:03).
                    bool fleeing = targetManager.HasActiveObjective<AIObjectiveFindSafety>() && !NeurotraumaCare.FleesOnlyForBreath(target);
                    bool busy = targetManager.HasActiveObjective<AIObjectiveCombat>() || fleeing;
                    // With a fight on, rear aid alone decides (it also backs off when enemies come close or have the line).
                    if (busy && !rear && !((critical || serious) && !RearAid.InFight(character, target))) { return; }
                    // Treating itself: left to it unless it is critical, serious by Neurotrauma's signs, or has nothing that helps.
                    if (targetManager.HasActiveObjective<AIObjectiveRescue>() && !critical && !serious && !NeurotraumaCare.SelfCareFutile(target)) { return; }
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
            Patients.SameTeam(attacker, ai.Character) &&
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
        public static void RescueTargetPostfix(Character target, Character character, ref bool ignoredAsMinorWounds, bool onlyTreatAutomaticallyIfMedicOrOrdered, ref bool __result, bool __runOriginal)
        {
            // 2.22.2 (K1, §11.4): Guard. When another mod's prefix skipped the original, CWP may only narrow its answer: a
            // target it refused stays refused (CWP's own rules below can still refuse more).
            bool asBase = Compat.Seen("AIObjectiveRescueAll.IsValidTarget", __runOriginal), before = __result;
            RescueTargetRules(target, character, ref ignoredAsMinorWounds, onlyTreatAutomaticallyIfMedicOrOrdered, ref __result);
            if (!asBase && !before) { __result = false; }
            // Last: a managed bot only goes where it can give something (or do CPR), and not right after giving up there.
            try
            {
                if (__result && Config.IsAuthority && character != null && Config.IsManagedBot(character) && !RescueGate.Allow(character, target)) { __result = false; }
                // A patient in our station while it is home (2.20.6): the sub's own patients first for ordinary care, and the
                // station's watch and cap (HomeScope's gate); someone down, out of breath or critical goes first anywhere.
                if (__result && Config.IsAuthority && character != null && character != target && HomeScope.Station != null && target?.CurrentHull?.Submarine is Submarine where &&
                    where == HomeScope.Station && !HomeScope.MayWorkAt(character, where, HomeWork.Rescue, LifeCritical(target))) { __result = false; }
                // 2.21.0: the reactor warden stays within its leash, except for a life with a clock (Board/Roster).
                if (__result && Config.IsAuthority && character != null && character != target && Roster.TetherBlocks(character, target?.CurrentHull, LifeCritical(target))) { __result = false; }
                // 2.21.0: with the work board's Treat on, only the leased patient, itself, a life nobody holds or one in its room (Patients.Treat).
                if (__result && Config.IsAuthority && character != null && character != target && !Patients.TreatAllows(character, target)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("RescueGate.Allow", e); }
        }

        /// <summary>First aid that can't wait, wherever the patient is: down, out of breath, critical, or fading within the minute.</summary>
        internal static bool LifeCritical(Character patient) =>
            patient.IsIncapacitated || patient.Oxygen < 0f || Triage.Critical(patient) || Triage.Urgent(patient);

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
                // A passenger is treated by one caretaker until it's urgent (Passengers.MayTreat), whichever rule lets it
                // (a dweller under dwellers="care" too, and one under "air" while their life is at stake: Passengers.TreatedNow).
                bool passenger = character != target && Passengers.TreatedNow(target);
                // A dweller the crew only gets air to (dwellers="air"), their life not at stake: a rescue target only while
                // down without air, so the drag to air (BuddyAid.ToAir) takes them where they can breathe.
                if (!__result && character != target && Passengers.AirOnly(target) && !passenger && Config.IsManagedBot(character) && character.AIController is HumanAIController airAI)
                {
                    ignoredAsMinorWounds = false;
                    __result = BuddyAid.NeedsDragToAir(target) && !target.IsInstigator && AIObjectiveRescueAll.IsValidTargetForAI(target, airAI, onlyTreatAutomaticallyIfMedicOrOrdered);
                    return;
                }
                // Escort-mission passengers are on another team: vanilla refuses them before looking at their wounds.
                if (!__result && passenger && Config.IsManagedBot(character) && character.AIController is HumanAIController passengerAI)
                {
                    if (Passengers.Treatable(target, character, passengerAI, onlyTreatAutomaticallyIfMedicOrOrdered, out bool minor))
                    {
                        ignoredAsMinorWounds = false;
                        __result = true;
                        return;
                    }
                    // Neurotrauma's organ damage or blood loss at full vitality: the caretaker still looks (and reports) below.
                    ignoredAsMinorWounds = minor || MedicalKnowledge.NeedsCare(target, character);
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
                // Neurotrauma's wounds (an arterial cut, blood loss) take no vitality: what a known treatment covers isn't minor
                // (a small wound being watched too, for a rescuer under a player's first-aid order).
                if (MedicalKnowledge.NeedsCare(target, character))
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
        /// Someone put into a stasis bag meanwhile: done for now (see <see cref="RescueTargetPostfix"/>). Only small wounds
        /// left that are being watched (<see cref="Watch"/>): done for now too.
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
                if (MedicalKnowledge.NeedsCare(target, character) && MedicalKnowledge.CanTreat(target, character))
                {
                    __result = false;
                    return false;
                }
                // Only small wounds left that are being watched (Watch) and nothing to give: done for now (vanilla would give
                // up and say it can't treat them).
                if (!Triage.Urgent(target) && Watch.WatchOnly(target) && !MedicalKnowledge.CanTreat(target, character))
                {
                    __result = true;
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
    }
}
