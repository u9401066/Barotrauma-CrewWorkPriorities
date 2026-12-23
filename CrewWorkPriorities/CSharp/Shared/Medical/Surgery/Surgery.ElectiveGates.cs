// 2.26.0 (package E, X1): when an operation that can wait is done at all: only docked (the owner, 12-23: never at sea, however quiet it
// is), calm and nobody about to cast off; nobody else in need of the medic; the patient on nothing that matters; and everything the
// operation takes there before the patient is called, asked with the surgeon's own gate for this very operation.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The gates of the operations that can wait: the ship, the medic, the patient, the surgeon.</summary>
    internal static partial class Surgery
    {
        /// <summary>Scratch: the live care plans.</summary>
        private static readonly List<CarePlan.Plan> electivePlans = new List<CarePlan.Plan>();

        /// <summary>Docked to an outpost or our own station, as the ship's mode knows it.</summary>
        private static bool Docked => ShipMode.Mode == ShipModeState.Docked;

        /// <summary>Arriving in port starts a new stay: the players hear of their own again. An alarm in port, or casting off, doesn't.</summary>
        private static void KeepStay()
        {
            if (!ShipMode.Gate(ShipGate.Calm) || inPort == Docked) { return; }
            inPort = Docked;
            if (inPort) { toldWaits.Clear(); }
        }

        /// <summary>Why now is no time for it (null: it is): an alarm, at sea, or a player at the helm to cast off (<see cref="Departure"/>).</summary>
        private static string NotNow() =>
            !ShipMode.Live || !ShipMode.Gate(ShipGate.Calm) ? "船上不平靜"
            : !Docked ? "要等靠港"
            : Departure.MachineState != DepartureState.Idle ? "要出港了" : null;

        /// <summary>Someone else needs the medic: an operation, a place by the bed, or first aid that somebody could give now (null: nobody).</summary>
        private static string MedicNeeded(Character except, double now)
        {
            foreach (var op in ops.Values) { if (op.Patient != except) { return $"正在替 {op.Patient.Name} 開刀"; } }
            foreach (var w in wants.Values) { if (w.Patient != except && now - w.At <= WantFresh) { return $"{w.Patient.Name} 要開刀"; } }
            foreach (var j in jobs.Values) { if (j.Patient != except) { return $"{j.Patient.Name} 要用病床"; } }
            electivePlans.Clear();
            CarePlan.Of(electivePlans);
            string who = null;
            foreach (var plan in electivePlans)
            {
                if (plan.Patient == null || plan.Patient == except || plan.FollowUp || plan.Advisory || !(plan.Life || RescueGate.Treatable(plan.Patient))) { continue; }
                who = plan.Patient.Name;
                break;
            }
            electivePlans.Clear();
            return who == null ? null : $"{who} 要治療";
        }

        /// <summary>An awake bot of the crew that could be asked now: at home, not waiting out a failed walk or a call that came to nothing.</summary>
        private static bool Callable(Character c, double now) =>
            Config.IsManagedBot(c) && Patients.IsCrew(c) && !c.IsIncapacitated && c.CurrentHull != null && MayMove(c) && JobOf(c) == null && !Operating(c) &&
            !(cooldowns.TryGetValue(c, out double until) && now < until) && !(callRest.TryGetValue(c, out double rest) && now < rest);

        /// <summary>What he needs an operation for that can wait, as far as the crew knows (null: nothing, or he waited for it in vain a while ago).</summary>
        private static Affliction ElectiveCause(Character c) =>
            MedicalKnowledge.SurgicalNeeds(c, null, Examined(c)).FirstOrDefault(a => MedicalKnowledge.ElectiveOperation(a) &&
                !(recalls.TryGetValue((c, a.Identifier), out double until) && GameClock.Now < until));

        /// <summary>
        /// Why he isn't called now (null: he is): an order or worse trouble of his own, work that counts more than a chore, no bed in reach, or
        /// no surgeon who has everything for this operation and nothing better to do.
        /// </summary>
        private static string NotReady(Character p, Affliction cause, out Character surgeon, out Station bed)
        {
            surgeon = null;
            bed = null;
            if (Off(p, GameClock.Now) is string off) { return off; }
            bed = BedFor(p, p, out string noBed, new Need { Cause = cause, Surgical = true });
            if (bed == null) { return noBed; }
            // With the bed's room: the reactor's warden doesn't leave it for this.
            if (Roster.WhyNot(p, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Rounds.Priority, bed.Hull, FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased)) is string busy)
            {
                return $"他{busy}";
            }
            if (Eta(p, bed) > Settings.SurgeryEta) { return "離病床太遠"; }
            var rules = MedicalKnowledge.SurgeryRules;
            // The plan the operating pass will make by the bed: not what a player has queued at the clinic.
            var plan = ClinicQueued(p, PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures));
            if (!plan.Ops.Any(o => Cures(o, cause))) { return string.Join("；", plan.Skipped.DefaultIfEmpty("沒有 bot 會做的術式")); }
            var room = bed.Hull;
            surgeon = NearestSurgeon(p, plan, rules, (m, able) => SurgeonBusy(m, room, able, cause), out string none);
            return surgeon == null ? none ?? "沒有醫官" : null;
        }

        /// <summary>The surgeon passes the gate, but not with this operation (an implant is missing), or it has better things to do (null: ready).</summary>
        private static string SurgeonBusy(Character m, Hull room, OpPlan able, Affliction cause)
        {
            if (!able.Ops.Any(o => Cures(o, cause))) { return string.Join("；", able.Skipped); }
            if (Rounds.Holds(m)) { return "在巡房"; }
            return Roster.WhyNot(m, new FreeNeed(WorkKind.Job, WorkClass.Support, Rounds.Priority + 1f, room, FreeFlags.Aboard | FreeFlags.BothHands,
                FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased));
        }

        private static bool Cures(MedicalKnowledge.OperationRow o, Affliction cause) => o.Elective && o.Afflictions.Contains(cause.Identifier);

        /// <summary>What calls it off up to the first cut (null: it goes on): the ship, a turn for the worse or an order, someone else who needs the medic.</summary>
        private static string Off(Character p, double now)
        {
            if (!Settings.Elective) { return "設定關了"; }
            if (NotNow() is string later) { return later; }
            // Before Busy: for someone in danger that one lets the bed come before an order, and this operation never does.
            if (Triage.Urgent(p) || AIObjectiveRescueAll.GetVitalityFactor(p) < Casualty.WoundedVitality) { return "他要先急救"; }
            return Busy(p, out string busy) ? busy : MedicNeeded(p, now);
        }

        /// <summary>Somebody aboard has the skill for the operation, whatever he is doing now.</summary>
        private static bool AnySurgeon(Affliction cause)
        {
            float skill = Math.Max(Settings.SkillDeep, MedicalKnowledge.Operations.Where(o => Cures(o, cause)).Select(o => o.Skill).DefaultIfEmpty(0f).Max());
            return Character.CharacterList.Any(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && NtBridge.SurgerySkill(c) >= skill);
        }
    }
}
