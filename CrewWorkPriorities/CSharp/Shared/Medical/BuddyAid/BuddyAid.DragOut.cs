using Barotrauma;
using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>
    /// 先拖出來 (out of the reach first, 2.21.1 醫療 hotfix). Play 12-09: the medic Lindy went down by two Ignis Latex
    /// Canisters and lay there while her burns went 40 → 56 → 70: every ointment the crew gave was outrun by the next
    /// contamination. Vanilla's drag only moves a patient out of a room it rates unsafe, and a room with a canister in a
    /// medkit is safe by its rules. Now a managed rescuer of a crewmate down in the reach of a known source aboard
    /// (<see cref="Hazards.At(Character)"/>: one that harms them; with &lt;Hazards emitters&gt;) first drags them to the
    /// nearest place clear of every hazard (<see cref="Hazards.SafeSpot"/>, found from the patient), then treats. The
    /// only reason for a bot to step into such a reach is this (<see cref="Hazards.Justified"/>).
    /// </summary>
    internal static partial class BuddyAid
    {
        private static readonly Dictionary<Character, double> dragOutSaid = new Dictionary<Character, double>();
        /// <summary>Drags out started per patient within the last minute: a way that keeps failing isn't tried forever.</summary>
        private static readonly Dictionary<Character, (int Count, double Since)> dragOutTries = new Dictionary<Character, (int, double)>();
        private const int DragOutTries = 3;

        /// <summary>Down within the reach of a known source aboard that harms them.</summary>
        internal static bool NeedsDragOut(Character patient) =>
            Hazards.Settings.Emitters && patient != null && !patient.IsDead && patient.IsIncapacitated && patient.Submarine != null &&
            Hazards.At(patient) is Hazards.Hazard h && h.Aboard && h.Source != null;

        /// <summary>
        /// From <see cref="ToAirPrefix"/>: the patient is down in a source's reach. True when this rescue is busy with it
        /// (walking up to the patient is vanilla's own next step; then a walk to the place clear of it, holding the patient).
        /// </summary>
        private static bool DragOut(AIObjectiveRescue rescue, Character rescuer, Character patient, double now)
        {
            if (!NeedsDragOut(patient) || Hazards.At(patient) is not Hazards.Hazard hazard) { return false; }
            if (!rescuer.CanInteractWith(patient)) { return false; }
            var tries = dragOutTries.TryGetValue(patient, out var t) && now - t.Since < 60.0 ? t : (0, now);
            if (tries.Item1 >= DragOutTries) { return false; }
            if (Hazards.SafeSpot(patient) is not WayPoint spot) { return false; }
            dragOutTries[patient] = (tries.Item1 + 1, tries.Item2);
            rescuer.SelectCharacter(patient);
            rescue.AddSubObjective(new AIObjectiveGoTo(spot, rescuer, rescue.objectiveManager, repeat: false, getDivingGearIfNeeded: false, priorityModifier: 1f, minimumCloseEnoughDistance: 40f)
            {
                SpeakIfFails = false,
                DebugLogWhenFails = false
            }, addFirst: true);
            if (dragOutSaid.TryGetValue(patient, out double said) && now - said < 30.0) { return true; }
            if (dragOutSaid.Count > 64) { dragOutSaid.Clear(); }
            dragOutSaid[patient] = now;
            Log.Detail(LogArea.Medical, $"[CWP 互助] {rescuer.Name}：{patient.Name} 倒在 {hazard.Reason} 的範圍裡（{Storage.HullName(patient.CurrentHull)}）→ 先拖到 {Storage.HullName(spot.CurrentHull)}，再急救", Color.LightBlue);
            Speech.Say(rescuer, Talk.Report, Topic.Buddy, $"{patient.DisplayName}倒在{hazard.Reason}旁邊，我先把他拖出來！", $"cwpdragout{patient.ID}", 30f, crew: true);
            return true;
        }

        /// <summary>The drag-out lines said this round (reset with the drags to air).</summary>
        private static void ResetDragOut()
        {
            dragOutSaid.Clear();
            dragOutTries.Clear();
        }
    }
}
