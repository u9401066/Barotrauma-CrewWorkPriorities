using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The hurt and the downed: whom to treat, whom to drag home.</summary>
    internal sealed partial class AIObjectiveEscort
    {
        /// <summary>
        /// The charge is down out there: the guards keep enemies off (the others stay clear while one is close), a medic
        /// treats in place (CPR, a fresh tank), and if no medic can (or the charge stays down too long) the nearest of the
        /// others drags the charge home; a lone escort does it all.
        /// </summary>
        private Job DownedJob(double now, List<AIObjectiveEscort> team)
        {
            var charge = Charge;
            // Not breathing out in the water: nothing to do for them there (2.20.4).
            bool drowning = Drowning(charge);
            var medic = drowning ? null : team.Where(e => e.Role == EscortRole.Medic && e.CanTreat(charge))
                .OrderBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition)).FirstOrDefault();
            bool gaveUp = Escort.TreatGaveUp(charge, now);
            if (Danger(charge.WorldPosition, out var enemy, out float gap))
            {
                if (Note($"danger{enemy.ID}", now, 20.0))
                {
                    Escort.Log(character, $"{charge.Name} 倒下，旁邊有 {enemy.DisplayName}（{gap / 100f:0} 公尺）→ {(Role == EscortRole.Guard ? "先清除" : "先保持距離")}", Color.Orange);
                }
                if (double.IsNaN(holdSince)) { holdSince = now; }
                // A medic still treats in place (leaving the downed to die is worse); with no guard to clear it, the
                // others only keep clear for a while, then go back to the charge (and drag once the way is clear).
                if (medic == this && !gaveUp)
                {
                    treatTarget = charge;
                    return Job.Treat;
                }
                // 2.20.2: clearing is limited. In play a lone guard "cleared first" for 68 s against a swarm that kept
                // coming while the player bled to death beside it. Now one pulls the charge out (the others cover).
                bool canFight = Role == EscortRole.Guard && HasRounds && !Hampered(character);
                string why = !Escort.Settings.Evacuate ? null : EvacuateRule(now - holdSince, Hostiles(charge.WorldPosition, DangerGap), OutsideRescue.BleedingOut(charge),
                    canFight || team.Any(e => e != this && e.Role == EscortRole.Guard && e.HasRounds && !Hampered(e.character)));
                if (why != null && !team.Any(e => e != this && e.Dragging == charge))
                {
                    // Whoever can't fight pulls; among fighters the nearest.
                    var puller = team.Where(e => e != medic || team.Count == 1)
                        .OrderBy(e => e.Role == EscortRole.Guard && e.HasRounds && !Hampered(e.character) && team.Count > 1 ? 1 : 0)
                        .ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition)).FirstOrDefault();
                    if (puller == this && (!evacuate || now >= dragRetry))
                    {
                        if (Note("evacuate", now, 20.0))
                        {
                            Escort.Log(character, $"{charge.Name} 倒下，{why} → 不再清敵，直接拖回船", Color.Orange);
                            Speech.Say(character, Talk.Alert, Topic.Escort, $"{charge.DisplayName} 倒下了，{why}，我先把人拖回船！掩護我！", $"cwpescortevac{character.ID}", null, Speech.LifeWarning, 30f, crew: true);
                        }
                        // A drag that just failed because of these very hostiles doesn't hold this one back.
                        if (!evacuate) { dragRetry = 0.0; }
                        evacuate = true;
                        dragTarget = charge;
                        return Job.Drag;
                    }
                }
                return Role == EscortRole.Guard || now - holdSince > HoldLimit ? Job.Follow : Job.Hold;
            }
            holdSince = double.NaN;
            evacuate = false;
            if (CanGiveAir(charge, now))
            {
                airTarget = charge;
                return Job.GiveAir;
            }
            bool tooLong = Escort.DownedFor(charge, now) > TreatBeforeDrag;
            // Someone is already dragging the charge home: the medic goes along instead of tugging at the same body.
            if (team.Any(e => e != this && e.Dragging == charge)) { return Job.Follow; }
            // A lone medic treats for a while, then drags; with company it keeps treating until someone starts dragging.
            if (medic == this && !gaveUp && (team.Count > 1 || !tooLong))
            {
                treatTarget = charge;
                return Job.Treat;
            }
            bool dragNow = medic == null || gaveUp || tooLong;
            if (!dragNow || now < dragRetry) { return Job.Follow; }
            // A guard keeps watch while someone else can drag.
            var dragger = team.Where(e => e != medic || team.Count == 1)
                .OrderBy(e => e.Role == EscortRole.Guard && team.Count > 2 ? 1 : 0)
                .ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, charge.WorldPosition))
                .FirstOrDefault();
            if (dragger != this) { return Job.Follow; }
            dragTarget = charge;
            return Job.Drag;
        }

        /// <summary>
        /// Why the downed charge is pulled out now although hostiles are still at them (null: keep clearing):
        /// nobody on the team can fight, a swarm, or the clearing took its time (short when the charge is dying).
        /// Checked by cwp:selftest.
        /// </summary>
        internal static string EvacuateRule(double clearing, int hostiles, bool dying, bool canFight) =>
            !canFight ? "沒有人能擋" : hostiles >= Escort.Swarm ? $"敵人太多（{hostiles} 隻）"
            : dying && clearing > DyingClear ? "傷患撐不久" : clearing > ClearLimit ? $"清了 {ClearLimit:0} 秒還有敵人" : null;

        private static int Hostiles(Vector2 position, float range) =>
            Character.CharacterList.Count(c => c.Enabled && !c.IsIncapacitated && HomeScope.HostileHere(c) && Vector2.DistanceSquared(c.WorldPosition, position) < range * range);

        /// <summary>
        /// A crewmate down out there (not the charge) whom nobody could get up in time, or with nobody to treat them: the
        /// one who drags them home (a helper first, then a guard; never the medic, and somebody stays with the charge).
        /// </summary>
        private Character MateToDrag(double now, List<AIObjectiveEscort> team)
        {
            if (job == Job.Drag && drag != null) { return drag.Patient == Charge ? null : drag.Patient; }
            if (now < dragRetry || Role == EscortRole.Medic) { return null; }
            foreach (var mate in Escort.MatesOf(Charge).Where(c => c != character && Players.Helpless(c)).OrderBy(Triage.Rank))
            {
                // Somebody stays with the charge, unless the mate is dying: then even the last escort takes them home
                // (2.20.4: with two guards out and one down, the other swam on beside the charge while he drifted off).
                bool dying = Drowning(mate) || OutsideRescue.BleedingOut(mate);
                if (!MayLeaveCharge(team.Count, dying)) { continue; }
                if (team.Any(e => e.Dragging == mate) || (mate.SelectedBy != null && mate.SelectedBy != character && !team.Any(e => e.character == mate.SelectedBy))) { continue; }
                // Right after a dose nothing more seems to help for a moment: whoever treats them isn't done yet.
                double downFor = Escort.DownedFor(mate, now);
                bool treatable = !Drowning(mate) && (team.Any(e => e.Treating == mate || e.CanTreat(mate)) || Escort.TreatedLately(mate, now));
                if (downFor < DragWait(treatable, Triage.Seizing(mate))) { continue; }
                // A hostile at them: only a dying mate is pulled out all the same (as the charge is).
                bool danger = Danger(mate.WorldPosition, out _, out _);
                if (danger && !(dying && Escort.Settings.Evacuate)) { continue; }
                var dragger = team.Where(e => e.Role != EscortRole.Medic && !e.IsDragging).OrderBy(e => e.Role == EscortRole.Guard ? 1 : 0)
                    .ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition)).FirstOrDefault();
                if (dragger == this)
                {
                    evacuate = danger;
                    return mate;
                }
            }
            return null;
        }

        /// <summary>An escort may leave the charge to drag a mate home: with another escort staying, or for a mate who is dying. Checked by cwp:selftest.</summary>
        internal static bool MayLeaveCharge(int team, bool mateDying) => team >= 2 || mateDying;

        /// <summary>The patient it is treating, for callouts.</summary>
        internal Character Treating => job == Job.Treat && treat != null ? treatTarget : null;

        private static bool NeedsCare(Character c, float threshold)
        {
            if (c.IsIncapacitated || Husks.NeedsCure(c)) { return true; }
            return (AIObjectiveRescueAll.GetVitalityFactor(c) < threshold || Triage.Urgent(c)) && AIObjectiveRescueAll.GetTreatableAfflictions(c, ignoreTreatmentThreshold: false).Any();
        }

        /// <summary>
        /// How long a downed crewmate is left where they are before someone drags them home: while somebody can treat
        /// them there, <see cref="TreatBeforeDrag"/>; a seizure ends by itself; else at once (2.20.4: a crewman who had
        /// stopped breathing in open water was "treated" for 40 s and then left). Checked by cwp:selftest.
        /// </summary>
        internal static double DragWait(bool treatable, bool seizing) => treatable ? TreatBeforeDrag : seizing ? NoHelpBeforeDrag : QuickDrag;

        private const double QuickDrag = 3.0;

        /// <summary>CPR takes a floor to kneel on: not in the water (vanilla can't either).</summary>
        internal static bool CprPossible(bool rescuerInWater, bool patientInWater) => !rescuerInWater && !patientInWater;

        /// <summary>Down in open water and not breathing (out of air, an arrest, a sign about breathing): only the sub helps.</summary>
        private static bool Drowning(Character c)
        {
            if (c == null || !c.IsIncapacitated || c.CurrentHull != null) { return false; }
            var vitals = Triage.VitalsOf(c);
            return c.Oxygen < 0f || vitals.Arrest || vitals.Breath;
        }

        /// <summary>Carries something that treats what the patient has (CPR counts where it can be given).</summary>
        public bool CanTreat(Character patient)
        {
            if (patient == null || patient.IsDead || character.Inventory == null) { return false; }
            if (Drowning(patient)) { return false; }
            if (patient.IsIncapacitated && patient.Oxygen < 0f && CprPossible(character.AnimController.InWater, patient.AnimController.InWater)) { return true; }
            // A look-up: vanilla's next item scores stay with the patient it asked about.
            MedicalKnowledge.Lookup(patient.CharacterHealth, suitabilities, character, null, predictFutureDuration: 10f);
            foreach (var pair in suitabilities)
            {
                if (pair.Value > 0f && AIObjectiveRescue.FindMedicalItem(character.Inventory, pair.Key) != null) { return true; }
            }
            return false;
        }

        /// <summary>Medic: the charge below the care threshold, crewmates out here below 60%. Others: the charge in a bad way with no medic along.</summary>
        private Character PickPatient(double now, List<AIObjectiveEscort> team)
        {
            var candidates = new List<(Character Who, float Threshold)>();
            if (Role == EscortRole.Medic)
            {
                // Above what the rescue itself treats to (90% for the player) it would only end at once and start again.
                candidates.Add((Charge, Math.Min(Escort.Settings.Care, Patients.CareThreshold(objectiveManager, character, Charge))));
                // The downed too (they used to be left out: no longer part of the team).
                foreach (var mate in Escort.MatesOf(Charge)) { if (mate != character) { candidates.Add((mate, TeamCare)); } }
            }
            else if (!team.Any(e => e != this && e.Role == EscortRole.Medic))
            {
                candidates.Add((Charge, HelpCare));
                // No medic along: whoever is down, by the nearest helper (a guard only without one).
                foreach (var mate in Escort.MatesOf(Charge).Where(c => c != character && c.IsIncapacitated))
                {
                    var helper = team.OrderBy(e => e.Role == EscortRole.Guard ? 1 : 0).ThenBy(e => Vector2.DistanceSquared(e.character.WorldPosition, mate.WorldPosition)).First();
                    if (helper == this) { candidates.Add((mate, 0f)); }
                }
            }
            Character best = null;
            double bestRank = double.MaxValue;
            foreach (var (who, threshold) in candidates)
            {
                if (who == null || who.Removed || who.IsDead) { continue; }
                if (treatCooldown.TryGetValue(who, out double until) && now < until) { continue; }
                if (who.SelectedBy != null && who.SelectedBy != character) { continue; }
                if (Vector2.Distance(character.WorldPosition, who.WorldPosition) > Escort.Settings.Leash) { continue; }
                if (!NeedsCare(who, threshold) || !CanTreat(who)) { continue; }
                // Whoever has the least time left.
                double rank = Triage.Rank(who);
                if (rank < bestRank)
                {
                    best = who;
                    bestRank = rank;
                }
            }
            // Stays with the one being treated, unless someone else is about to die and this one isn't.
            if (job == Job.Treat && treatTarget != null && treat != null && candidates.Any(c => c.Who == treatTarget) && NeedsCare(treatTarget, 100f) &&
                !(best != null && best != treatTarget && Triage.Of(best).Death < Triage.Settings.Horizon && Triage.Rank(treatTarget) > bestRank + SwitchMargin))
            {
                return treatTarget;
            }
            return best;
        }
    }
}
