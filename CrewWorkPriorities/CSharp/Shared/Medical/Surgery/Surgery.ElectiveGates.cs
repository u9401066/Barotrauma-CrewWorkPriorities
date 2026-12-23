// 2.26.0 (package E, X1): when an operation that can wait is done at all. Best in port; at sea only when it has been quiet for a while and
// no fight is on the list; nobody else in need of the medic; the patient on nothing that matters; and everything the operation takes there
// before the patient is called, asked with the surgeon's own gate for this very operation.
using Barotrauma;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The gates of the operations that can wait: the ship, the medic, the patient, the surgeon.</summary>
    internal static partial class Surgery
    {
        /// <summary>At sea it has to have been calm for this long (s): a guess, a little more than an operation takes.</summary>
        private const double SeaCalm = 120.0;

        /// <summary>Since when the ship has been calm (docked or cruising, no incident, nobody called for; NaN: it isn't).</summary>
        private static ref double calmAt => ref Mine.calmAt;
        /// <summary>Scratch: the live care plans.</summary>
        private static readonly List<CarePlan.Plan> electivePlans = new List<CarePlan.Plan>();

        /// <summary>Since when it has been calm, and whether this is still the stay in which the players were told.</summary>
        private static void KeepCalm(double now)
        {
            if (!ShipMode.Gate(ShipGate.Calm))
            {
                calmAt = double.NaN;
                return;
            }
            if (double.IsNaN(calmAt)) { calmAt = now; }
            if (stayDocked == InPort) { return; }
            stayDocked = InPort;
            toldWaits.Clear();
        }

        private static bool InPort => ShipMode.Mode == ShipModeState.Docked;

        /// <summary>Why the ship has no hour to spare for it (null: it has).</summary>
        private static string NotNow(double now)
        {
            if (double.IsNaN(calmAt)) { return "船上不平靜"; }
            if (HomeScope.Recall) { return "要出港了"; }
            if (InPort) { return null; }
            return now - calmAt < SeaCalm ? "海上剛平靜下來" : FightAhead() ? "這趟還有仗要打，打完再說" : null;
        }

        /// <summary>
        /// A mission of this round that is a fight isn't over (vanilla's State: 1 once it is won, 2 for an enemy vessel, whose 1 is "found"):
        /// nobody lies on the table on the way there.
        /// </summary>
        private static bool FightAhead()
        {
            foreach (var m in GameMain.GameSession?.Missions ?? Enumerable.Empty<Mission>())
            {
                if (m.Completed || m.Failed) { continue; }
                if (m is SubmarineEncounterMission ? m.State < 2 : m is MonsterMission or EliminateTargetsMission && m.State < 1) { return true; }
            }
            return false;
        }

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
            if (Roster.WhyNot(p, new FreeNeed(WorkKind.Errand, WorkClass.Upkeep, Rounds.Priority, null, FreeFlags.Aboard, FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased)) is string busy)
            {
                return $"他{busy}";
            }
            bed = BedFor(p, p, out string noBed, new Need { Cause = cause, Surgical = true });
            if (bed == null) { return noBed; }
            if (Eta(p, bed) > Settings.SurgeryEta) { return "離病床太遠"; }
            var rules = MedicalKnowledge.SurgeryRules;
            var plan = PlanFor(Findings(p, Examined(p)), MedicalKnowledge.Operations, SettingOn, Settings.Procedures);
            if (!plan.Ops.Any(o => Cures(o, cause))) { return string.Join("；", plan.Skipped.DefaultIfEmpty("沒有 bot 會做的術式")); }
            surgeon = NearestSurgeon(p, plan, rules, (m, able) => SurgeonBusy(m, p, able, cause), out string none);
            return surgeon == null ? none ?? "沒有醫官" : null;
        }

        /// <summary>The surgeon passes the gate, but not with this operation (an implant is missing), or it has better things to do (null: ready).</summary>
        private static string SurgeonBusy(Character m, Character p, OpPlan able, Affliction cause)
        {
            if (!able.Ops.Any(o => Cures(o, cause))) { return string.Join("；", able.Skipped); }
            if (Rounds.Holds(m)) { return "在巡房"; }
            return Roster.WhyNot(m, new FreeNeed(WorkKind.Job, WorkClass.Support, Rounds.Priority + 1f, p.CurrentHull, FreeFlags.Aboard | FreeFlags.BothHands,
                FreeClaims.Unfit | FreeClaims.Escape | FreeClaims.Leased));
        }

        private static bool Cures(MedicalKnowledge.OperationRow o, Affliction cause) => o.Elective && o.Afflictions.Contains(cause.Identifier);

        /// <summary>What calls it off up to the first cut (null: it goes on): the ship, an order or a turn for the worse, someone else who needs the medic.</summary>
        private static string Off(Character p, double now)
        {
            if (!Settings.Elective) { return "設定關了"; }
            if (double.IsNaN(calmAt)) { return "船上不平靜"; }
            if (HomeScope.Recall) { return "要出港了"; }
            if (Busy(p, out string busy)) { return busy; }
            return Triage.Urgent(p) ? "他要先急救" : MedicNeeded(p, now);
        }

        /// <summary>Somebody aboard has the skill for the operation, whatever he is doing now.</summary>
        private static bool AnySurgeon(Affliction cause)
        {
            float skill = Math.Max(Settings.SkillDeep, MedicalKnowledge.Operations.Where(o => Cures(o, cause)).Select(o => o.Skill).DefaultIfEmpty(0f).Max());
            return Character.CharacterList.Any(c => Config.IsManagedBot(c) && WorldState.IsCaregiver(c) && NtBridge.SurgerySkill(c) >= skill);
        }
    }
}
