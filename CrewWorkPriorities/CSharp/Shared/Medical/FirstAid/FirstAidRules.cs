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
                // 2.22.6 K2 (SPEC-2.22.6 §3.9): this module's AIObjectiveRescue bodies (Resuscitation's GiveTreatment, ApplyTreatment
                // and OnAbandon, RescueDonePrefix, RescueHeldPrefix/Postfix, RescuePriorityPostfix) are called from the merged
                // patches of 醫療補丁 (Medical/Patches/RescuePatches), in their old order.
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTargetForAI", typeof(FirstAidRules), postfix: nameof(RescueValidTargetPostfix));
                p.Patch(typeof(AIObjectiveRescueAll), "IsValidTarget", typeof(FirstAidRules), postfix: nameof(RescueTargetPostfix),
                    args: new[] { typeof(Character), typeof(Character), typeof(bool).MakeByRefType(), typeof(bool) });
                p.Patch(typeof(AIObjectiveRescueAll), "GetTargetPriority", typeof(FirstAidRules), postfix: nameof(RescueAllTargetPriorityPostfix));
                p.Patch(typeof(CharacterHealth), nameof(CharacterHealth.GetSuitableTreatments), typeof(FirstAidRules), postfix: nameof(CriticalTreatmentPostfix));
            }
        };

        /// <summary>
        /// CWP's rules on vanilla's list of suitable treatments (FirstAidRules.Treatments.cs: <see cref="TreatmentRules"/>), on
        /// the authority, through the memo of the answers (2.22.6, SPEC-2.22.6 §3.9: <see cref="MemoSuitable"/>; vanilla's
        /// own body always runs before this).
        /// </summary>
        public static void CriticalTreatmentPostfix(CharacterHealth __instance, Dictionary<Identifier, float> treatmentSuitability,
            Character user, Limb limb, bool ignoreHiddenAfflictions, bool checkTreatmentThreshold, bool checkTreatmentSuggestionThreshold, float predictFutureDuration)
        {
            // 2.22.2 (K1, SPEC §3.1 M2): one call in 16 timed (cwp_perf "選藥（補丁，抽樣）"; a timing line only).
            long sampled = Perf.SampleBegin(TreatmentsSlot);
            try
            {
                if (!Config.IsAuthority) { return; }
                MemoSuitable.Run(__instance, treatmentSuitability, user, limb, ignoreHiddenAfflictions, checkTreatmentThreshold,
                    checkTreatmentSuggestionThreshold, predictFutureDuration);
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
                    // 2.22.10 (lint R18 → 0): no WorldState.Refresh here; the frame driver refreshes it every second (slicer
                    // always on since 2.22.9), and the lazy chain's callers outside patches drive it when no frame came for 2 s.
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
                if (__result && Config.IsAuthority && character != null && !MayGo(character, target)) { __result = false; }
            }
            catch (Exception e) { ModLog.Error("RescueGate.Allow", e); }
        }

        /// <summary>
        /// The first-aid check's rules after the rescue gate, for a rescuer going to someone else: the station's gate, the
        /// reactor warden's leash and the Treat lease. 2.22.10.1 review (correct-r1-5): the rescue gate's errand over the dock
        /// asks them too, so the item isn't handed to a bot these rules then keep away from the patient.
        /// </summary>
        internal static bool MayGo(Character character, Character target)
        {
            if (character == null || character == target) { return true; }
            // A patient in our station while it is home (2.20.6): the sub's own patients first for ordinary care, and the
            // station's watch and cap (HomeScope's gate); someone down, out of breath or critical goes first anywhere, and
            // (2.22.10.1 review r3, correct-r3-1/medical-r3-1) so does the renewal of a hold that wears off (LifeWork).
            bool life = LifeWork(target);
            if (HomeScope.Station != null && target?.CurrentHull?.Submarine is Submarine where && where == HomeScope.Station &&
                !HomeScope.MayWorkAt(character, where, HomeWork.Rescue, life, StationCapExempt(target), Sides.IsCrew(target))) { return false; }
            // 2.21.0: the reactor warden stays within its leash, except for a life with a clock (Board/Roster).
            if (Roster.TetherBlocks(character, target?.CurrentHull, life)) { return false; }
            // 2.21.0: with the work board's Treat on, only the leased patient, itself, a life nobody holds or one in its room (Patients.Treat).
            return Patients.TreatAllows(character, target);
        }

        /// <summary>
        /// Hotfix 2.22.6.1 (H3, &lt;HomeFixes playercare&gt;): a player patient in our station isn't held back by the station hands
        /// cap (only the cap: not the tether, the sub watch or the recall, which LifeCritical would also lift).
        /// </summary>
        internal static bool StationCapExempt(Character patient) => Fixes.HomePlayerCare.On && Patients.IsPlayerPatient(patient);

        /// <summary>First aid that can't wait, wherever the patient is: down, out of breath, critical, or fading within the minute.</summary>
        internal static bool LifeCritical(Character patient) =>
            patient.IsIncapacitated || patient.Oxygen < 0f || Triage.Critical(patient) || Triage.Urgent(patient);

        /// <summary>
        /// Care that goes past the station's gate and the reactor warden's leash: <see cref="LifeCritical"/>, or a hold that may be
        /// renewed now or wore off (<see cref="Triage.WearingOff"/>; false with &lt;CareFixes wearoff&gt; off, so that is 2.22.10).
        /// 2.22.10.1 review r3 (correct-r3-1, medical-r3-1): the board priced the renewal as Life, but these gates still took it
        /// for ordinary care, so the rescuer it was given was turned back until the sign was past critical (play 12-21).
        /// </summary>
        internal static bool LifeWork(Character patient) => patient != null && (LifeCritical(patient) || Triage.WearingOff(patient));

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
                // 2.22.10.1 review round 5 (medical-r5-1, play 12-21): a hold that may be renewed now or wore off
                // (Triage.WearingOff) is a target at full vitality too: under the needle the signs sit below vanilla's treatment
                // thresholds (a tamponade held at 7, threshold 10), so vanilla says no without calling it minor and nobody took
                // the renewal on (nor asked for it over the dock) until the needle was gone and the sign past its threshold.
                // Vanilla's own refusals before its wound test are asked again here (an instigator, a pet, not crew, IsValidTargetForAI).
                if (!__result && character != target && Config.IsManagedBot(character) && Triage.WearingOff(target) &&
                    character.AIController is HumanAIController renewAI && !target.IsInstigator && !target.IsPet && target.InvisibleTimer <= 0f &&
                    Sides.IsCrew(target) && Sides.IsCrew(character) &&
                    AIObjectiveRescueAll.IsValidTargetForAI(target, renewAI, onlyTreatAutomaticallyIfMedicOrOrdered))
                {
                    ignoredAsMinorWounds = false;
                    __result = !passenger || Passengers.MayTreat(character, target);
                    return;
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
                // 2.22.10.1 review round 5 (medical-r5-1): so is a hold to renew (Triage.WearingOff), whose sign sits below the
                // threshold NeedsCare asks for (the target check takes it on; vanilla would call it healed at once).
                if ((MedicalKnowledge.NeedsCare(target, character) || (target != character && Triage.WearingOff(target))) &&
                    MedicalKnowledge.CanTreat(target, character))
                {
                    __result = false;
                    return false;
                }
                // Review round 6 (medical-r6-2): nor while the rescuer carries a renewal for the hold that wears off, though the
                // look-up may say no this tick: vanilla would call it healed, or find nothing to give and give up.
                if (target != character && Triage.WearingOff(target) && CarriesRenewal(character, target))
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

        /// <summary>
        /// Review round 6 (medical-r6-2): the rescuer carries an item that saves from the sign whose hold wears off
        /// (Triage.LapseOf: the needle for a held tamponade).
        /// </summary>
        private static bool CarriesRenewal(Character rescuer, Character patient) =>
            rescuer?.Inventory != null && Triage.LapseOf(patient) is Triage.Lapse l &&
            Resuscitation.SaversFor(l.Affliction).Any(id => AIObjectiveRescue.FindMedicalItem(rescuer.Inventory, id) != null);
    }
}
