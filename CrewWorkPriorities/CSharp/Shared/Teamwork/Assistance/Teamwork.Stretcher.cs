using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>
    /// The downed carried to a medic or to a safe room, at home (aboard, and in our station while it is home): the crew and
    /// whoever the crew treats (2.20.7: Patients.InCare, so the station's dwellers too, only within the station).
    /// </summary>
    internal static partial class Teamwork
    {
        private static void ScanStretcher(Submarine mainSub, double now)
        {
            if (WorldState.Boarded) { return; }
            foreach (var patient in Character.CharacterList)
            {
                if (patient.Removed || patient.IsDead || !patient.IsIncapacitated || !patient.IsHuman) { continue; }
                if (!(Patients.IsCrew(patient) || Passengers.TreatedNow(patient)) || patient.CurrentHull == null || !HomeScope.IsAtHome(patient)) { continue; }
                if (patient.SelectedBy != null || Surgery.Operating(patient)) { continue; }
                // By a treatment bed already, or on the way there (Surgery): left alone; one pushed out of range is not, and
                // neither is one whose room by the bed turned deadly (fire, flood: out of there first).
                if (Surgery.Active && ((Surgery.InZone(patient) && Safe(patient.CurrentHull)) || Surgery.Carried(patient))) { continue; }
                string key = $"stretcher:{patient.ID}";
                if (Busy(key, now)) { continue; }
                if (BeingTreated(patient, null) || Caregivers().Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < 300f)) { continue; }
                var destination = Destination(patient, out string why, out var bed);
                if (destination == null || (destination == patient.CurrentHull && bed == null)) { continue; }
                // A dweller stays in the station (out of it they would be nobody's patient).
                if (Patients.StaysInPlace(patient) && destination.Submarine != patient.CurrentHull.Submarine) { continue; }
                var helper = PickHelper(patient.WorldPosition, StretcherPriority, c => !WorldState.IsCaregiver(c) && WorldState.HasHands(c, both: true), except: patient);
                if (helper == null) { continue; }
                var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
                string to = destination.DisplayName?.Value ?? "?";
                if (bed != null)
                {
                    // To the bed, not just into its room (the foot of the ladder is out of its range).
                    var toBed = new AIObjectiveToBed(helper, manager, patient, bed.Station, StretcherPriority, keepHold: false);
                    Start(Kind.Stretcher, key, helper, patient, null, toBed, $"{Room(patient)} → {to} 的病床", StretcherCooldown, now);
                    if (!manager.Objectives.Contains(toBed)) { continue; }
                    Surgery.StartJob(patient, bed, helper, Surgery.How.Stretcher);
                    DebugConsole.NewMessage($"[CWP 協作] 傷患後送：{patient.Name} 倒在 {Room(patient)}（{why}）→ {helper.Name} 把人拖到 {to} 的病床旁", Color.LightBlue);
                    return;
                }
                var objective = new AIObjectiveStretcher(helper, manager, patient, destination, StretcherPriority);
                Start(Kind.Stretcher, key, helper, patient, null, objective, $"{Room(patient)} → {to}", StretcherCooldown, now);
                DebugConsole.NewMessage($"[CWP 協作] 傷患後送：{patient.Name} 倒在 {Room(patient)}（{why}）→ {helper.Name} 把人拖到 {to}", Color.LightBlue);
                Speech.Say(helper, Talk.Report, Topic.Teamwork, $"{patient.DisplayName}倒下了，我把人拖去{to}。", $"cwpstretcher{patient.ID}", 60f, fresh: true);
                return;
            }
        }

        /// <summary>Some bot (not <paramref name="except"/>) is treating the patient (a medic, or a first-aider fetching medicine).</summary>
        internal static bool BeingTreated(Character patient, Character except, float within = float.MaxValue) =>
            Character.CharacterList.Any(c => c != except && c != patient && c.IsBot && c.AIController is HumanAIController ai &&
                MedicDuty.RescueTarget(ai) == patient && Vector2.Distance(c.WorldPosition, patient.WorldPosition) < within);

        private static IEnumerable<Character> Caregivers() =>
            Character.CharacterList.Where(c => c.IsBot && WorldState.IsCaregiver(c) && WorldState.IsAvailable(c) && c.AIController is HumanAIController);

        /// <summary>
        /// Where the downed patient should go: out of a room that is killing them; to the medic busy with someone else;
        /// to the medbay when no medic is free nearby. Null: stay (the medic is coming, or there's nowhere better). A patient
        /// better off by a treatment bed goes there first (<paramref name="bed"/>: next to it, also within its own room).
        /// </summary>
        private static Hull Destination(Character patient, out string why, out Surgery.Plan bed)
        {
            why = null;
            bed = null;
            var here = patient.CurrentHull;
            bool deadly = !Safe(here);
            var free = Caregivers().Where(m => MedicDuty.RescueTarget((HumanAIController)m.AIController) == null).ToList();
            bool medicComing = free.Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < MedicNear);
            if (!deadly && medicComing) { return null; }
            if (Surgery.Settings.Stretcher && Surgery.Decide(patient, null, Surgery.Examined(patient), out var plan) == Surgery.Decision.Go)
            {
                why = plan.Why;
                bed = plan;
                return plan.Station.Hull;
            }
            // The medic is treating someone else: bring the patient there (a treatment station). Not for convenience
            // through water or danger (the patient lies with the head at the floor): only out of a room that is killing them.
            var busy = Caregivers().Select(m => (m, MedicDuty.RescueTarget((HumanAIController)m.AIController))).FirstOrDefault(x => x.Item2 != null && x.Item2 != patient).m;
            if (busy?.CurrentHull != null && busy.CurrentHull != here && Safe(busy.CurrentHull) && HomeScope.IsHome(busy.CurrentHull.Submarine) &&
                (deadly || Surgery.DragRouteSafe(patient, null, busy.CurrentHull, busy.CurrentHull, out _)))
            {
                why = $"醫師 {busy.Name} 正在 {busy.CurrentHull.DisplayName?.Value} 治療別人";
                return busy.CurrentHull;
            }
            var medbay = Storage.MedicalHull(patient.WorldPosition);
            if (medbay != null && medbay != here && Safe(medbay) && (deadly || free.Count == 0 || !medicComing) &&
                (deadly || Surgery.DragRouteSafe(patient, null, medbay, medbay, out _)))
            {
                why = deadly ? "這裡會要命" : free.Count == 0 ? "醫師都在忙" : "醫師離得遠";
                return medbay;
            }
            if (deadly)
            {
                why = "這裡會要命";
                // The nearest safe room at home, the patient's own place first (HomeScope.RankBreathable, as the drag to air).
                var place = HomeScope.PlaceOf(patient.Submarine);
                return Hull.HullList.Where(h => h != here && HomeScope.IsHome(h.Submarine) && Safe(h) && OutsideRescue.Settled(h))
                    .OrderBy(h => HomeScope.RankBreathable(Vector2.Distance(h.WorldPosition, patient.WorldPosition), HomeScope.PlaceOf(h.Submarine) == place, h.OxygenPercentage, 0f, false))
                    .FirstOrDefault();
            }
            return null;
        }

        /// <summary>No fire, breathable, not flooding, no known intruder.</summary>
        internal static bool Safe(Hull hull) =>
            hull != null && hull.FireSources.Count == 0 && hull.WaterPercentage < 40f && hull.OxygenPercentage > 30f && hull.LethalPressure <= 0f &&
            !WorldState.Intruders.Any(e => (e.CurrentHull ?? e.AnimController?.CurrentHull) == hull);
    }
}
