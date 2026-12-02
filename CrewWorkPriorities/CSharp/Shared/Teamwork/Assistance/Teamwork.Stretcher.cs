using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace CrewWorkPriorities
{
    /// <summary>The downed carried to a medic or to a safe room.</summary>
    internal static partial class Teamwork
    {
        private static void ScanStretcher(Submarine mainSub, double now)
        {
            if (WorldState.Boarded) { return; }
            foreach (var patient in Character.CharacterList)
            {
                if (patient.Removed || patient.IsDead || !patient.IsIncapacitated || !patient.IsHuman) { continue; }
                if (!(patient.IsOnPlayerTeam || Passengers.IsPassenger(patient)) || patient.CurrentHull == null || !WorldState.IsInside(patient, mainSub)) { continue; }
                if (patient.SelectedBy != null) { continue; }
                string key = $"stretcher:{patient.ID}";
                if (Busy(key, now)) { continue; }
                if (BeingTreated(patient, null) || Caregivers().Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < 300f)) { continue; }
                var destination = Destination(patient, out string why);
                if (destination == null || destination == patient.CurrentHull) { continue; }
                var helper = PickHelper(patient.WorldPosition, StretcherPriority, c => !WorldState.IsCaregiver(c) && WorldState.HasHands(c, both: true), except: patient);
                if (helper == null) { continue; }
                var manager = ((HumanAIController)helper.AIController).ObjectiveManager;
                var objective = new AIObjectiveStretcher(helper, manager, patient, destination, StretcherPriority);
                string to = destination.DisplayName?.Value ?? "?";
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
        /// to the medbay when no medic is free nearby. Null: stay (the medic is coming, or there's nowhere better).
        /// </summary>
        private static Hull Destination(Character patient, out string why)
        {
            why = null;
            var here = patient.CurrentHull;
            bool deadly = !Safe(here);
            var free = Caregivers().Where(m => MedicDuty.RescueTarget((HumanAIController)m.AIController) == null).ToList();
            bool medicComing = free.Any(m => Vector2.Distance(m.WorldPosition, patient.WorldPosition) < MedicNear);
            if (!deadly && medicComing) { return null; }
            // The medic is treating someone else: bring the patient there (a treatment station).
            var busy = Caregivers().Select(m => (m, MedicDuty.RescueTarget((HumanAIController)m.AIController))).FirstOrDefault(x => x.Item2 != null && x.Item2 != patient).m;
            if (busy?.CurrentHull != null && busy.CurrentHull != here && Safe(busy.CurrentHull) && WorldState.IsCrewSub(busy.CurrentHull.Submarine))
            {
                why = $"醫師 {busy.Name} 正在 {busy.CurrentHull.DisplayName?.Value} 治療別人";
                return busy.CurrentHull;
            }
            var medbay = Storage.MedicalHull(patient.WorldPosition);
            if (medbay != null && medbay != here && Safe(medbay) && (deadly || free.Count == 0 || !medicComing))
            {
                why = deadly ? "這裡會要命" : free.Count == 0 ? "醫師都在忙" : "醫師離得遠";
                return medbay;
            }
            if (deadly)
            {
                why = "這裡會要命";
                return Hull.HullList.Where(h => h != here && WorldState.IsCrewSub(h.Submarine) && Safe(h) && OutsideRescue.Settled(h))
                    .OrderBy(h => Vector2.DistanceSquared(h.WorldPosition, patient.WorldPosition)).FirstOrDefault();
            }
            return null;
        }

        /// <summary>No fire, breathable, not flooding, no known intruder.</summary>
        internal static bool Safe(Hull hull) =>
            hull != null && hull.FireSources.Count == 0 && hull.WaterPercentage < 40f && hull.OxygenPercentage > 30f && hull.LethalPressure <= 0f &&
            !WorldState.Intruders.Any(e => (e.CurrentHull ?? e.AnimController?.CurrentHull) == hull);
    }
}
